import { afterEach, expect, test, vi } from 'vitest'
import { DeviceHubHttpClient } from 'api/DeviceHubHttpClient'
import { BackendAPICaller } from 'api/ApiCaller'

afterEach(() => vi.unstubAllGlobals())

test('every hub poll uses current header auth, never cookies or redirects', async () => {
    const getToken = vi.fn().mockResolvedValue('opaque-device-token')
    const onResponse = vi.fn()
    const fetchMock = vi.fn().mockResolvedValue(new Response('poll-result'))
    vi.stubGlobal('fetch', fetchMock)
    const client = new DeviceHubHttpClient('https://backend.example/hub/device', getToken, onResponse)
    const response = await client.send({
        method: 'GET',
        url: 'https://backend.example/hub/device?id=connection-id',
        headers: { Authorization: 'Bearer old-cached-token' },
    })
    expect(response.content).toBe('poll-result')
    expect(fetchMock).toHaveBeenCalledWith(
        'https://backend.example/hub/device?id=connection-id',
        expect.objectContaining({
            headers: { Authorization: 'Bearer opaque-device-token' },
            credentials: 'omit',
            redirect: 'error',
        })
    )
    expect(onResponse).toHaveBeenCalledWith(200)
    expect(getToken).toHaveBeenCalledTimes(3)
})

test.each([
    'https://sara.example/hub/device',
    'https://backend.example/hub',
    'https://backend.example/hub/device?access_token=secret',
])('rejects unsafe hub destination %s before acquiring credentials', async (url) => {
    const getToken = vi.fn()
    const fetchMock = vi.fn()
    vi.stubGlobal('fetch', fetchMock)
    const client = new DeviceHubHttpClient('https://backend.example/hub/device', getToken)
    await expect(client.send({ method: 'GET', url })).rejects.toThrow('configured backend')
    expect(getToken).not.toHaveBeenCalled()
    expect(fetchMock).not.toHaveBeenCalled()
})

test('revocation on a hub poll is reported immediately', async () => {
    const onResponse = vi.fn()
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('', { status: 401 })))
    const client = new DeviceHubHttpClient('https://backend.example/hub/device', async () => 'device', onResponse)
    expect((await client.send({ method: 'GET', url: 'https://backend.example/hub/device' })).statusCode).toBe(401)
    expect(onResponse).toHaveBeenCalledWith(401)
})

test('tile/blob denials use device cleanup without retrying', async () => {
    const onResponse = vi.fn()
    const fetchMock = vi.fn().mockResolvedValue(new Response('', { status: 403 }))
    vi.stubGlobal('fetch', fetchMock)
    const api = new BackendAPICaller(async () => 'device', 'https://backend.example', { device: true, onResponse })
    await expect(api.GET_BLOB('pointilla/map/tiles/plant/0/1/1/1')).rejects.toMatchObject({ statusCode: 403 })
    expect(fetchMock).toHaveBeenCalledOnce()
    expect(onResponse).toHaveBeenCalledWith(403)
})

test('employee API calls retain their fresh-token retry on 401', async () => {
    const fetchMock = vi
        .fn()
        .mockResolvedValueOnce(new Response('', { status: 401 }))
        .mockResolvedValueOnce(Response.json([]))
    vi.stubGlobal('fetch', fetchMock)
    const getToken = vi.fn().mockResolvedValueOnce('expired-user-token').mockResolvedValueOnce('fresh-user-token')
    const api = new BackendAPICaller(getToken, 'https://backend.example')
    await api.GET('installations')
    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(new Headers(fetchMock.mock.lastCall![1].headers).get('Authorization')).toBe('Bearer fresh-user-token')
})

test('a late response for a replaced credential cannot revoke the new session', async () => {
    let token = 'old-device'
    let respond!: (value: Response) => void
    const onResponse = vi.fn()
    vi.stubGlobal(
        'fetch',
        vi.fn(
            () =>
                new Promise<Response>((resolve) => {
                    respond = resolve
                })
        )
    )
    const api = new BackendAPICaller(async () => token, 'https://backend.example', { device: true, onResponse })
    const pending = api.GET('installations')
    const rejected = expect(pending).rejects.toThrow('Device session changed')
    await vi.waitFor(() => expect(respond).toBeDefined())
    token = 'new-device'
    respond(new Response('', { status: 401 }))
    await rejected
    expect(onResponse).not.toHaveBeenCalled()
})
