import { act } from 'react'
import { createRoot, Root } from 'react-dom/client'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import App, { queryClient } from '../../src/App'
import { deviceStorageKey } from 'contexts/DeviceSession'

vi.mock('config', () => ({
    config: {
        BACKEND_URL: 'https://backend.example',
        BACKEND_API_SIGNALR_URL: 'https://backend.example/hub',
        SARA_URL: 'https://sara.example',
        FRONTEND_BASE_ROUTE: '/flotilla',
    },
}))
vi.mock('api/AuthConfig', () => ({ backendLoginRequest: {}, saraLoginRequest: {} }))
const { msalState, hubOptions } = vi.hoisted(() => ({
    msalState: { accounts: [], inProgress: 'none' },
    hubOptions: vi.fn(),
}))
vi.mock('@azure/msal-react', () => ({ useMsal: () => msalState }))
vi.mock('@microsoft/signalr', async (importOriginal) => ({
    ...(await importOriginal<typeof import('@microsoft/signalr')>()),
    HubConnectionBuilder: class {
        withUrl(...args: unknown[]) {
            hubOptions(...args)
            return this
        }
        withAutomaticReconnect() {
            return this
        }
        configureLogging() {
            return this
        }
        build() {
            return {
                state: 'Connected',
                start: async () => {},
                stop: async () => {},
                on: () => {},
                off: () => {},
                onclose: () => {},
                onreconnected: () => {},
                onreconnecting: () => {},
            }
        }
    },
}))

let root: Root
let container: HTMLDivElement
const fetchMock = vi.fn<typeof fetch>()
let inspectionStatus = 200
let missionStatus = 200

beforeEach(() => {
    vi.stubGlobal('IS_REACT_ACT_ENVIRONMENT', true)
    vi.stubGlobal('fetch', fetchMock)
    window.localStorage.clear()
    window.localStorage.setItem('flotilla-language', 'en')
    window.localStorage.setItem(deviceStorageKey, 'device-test-credential')
    window.history.replaceState(null, '', '/flotilla/test/dashboard')
    inspectionStatus = 200
    missionStatus = 200
    hubOptions.mockClear()
    fetchMock.mockReset().mockImplementation(async (input, options) => {
        const url = new URL(String(input))
        expect(url.origin).toBe('https://backend.example')
        expect(new Headers(options?.headers).get('Authorization')).toBe('Bearer device-test-credential')
        expect(options?.method).toBe('GET')
        if (url.pathname === '/auth/devices/me')
            return Response.json({
                isAdmin: false,
                installationRoles: [{ installationCode: 'test', hasWriteAccess: false }],
            })
        if (url.pathname === '/installations')
            return Response.json([{ id: 'installation-test', installationCode: 'test', name: 'Test installation' }])
        if (url.pathname === '/dashboard/sara/api/inspection-record')
            return inspectionStatus === 200
                ? Response.json({ items: [] })
                : new Response('', { status: inspectionStatus })
        if (url.pathname === '/missions/runs' && missionStatus !== 200)
            return new Response('', { status: missionStatus })
        const expectedReads = [
            '/robots/installation-code/test',
            '/inspectionAreas/installation/test',
            '/missions/definitions',
            '/missions/definitions/auto-scheduled',
            '/missions/runs',
        ]
        if (!expectedReads.includes(url.pathname)) throw new Error(`Unexpected dashboard request: ${url.pathname}`)
        return Response.json([], { headers: { Pagination: '{}' } })
    })
    container = document.createElement('div')
    document.body.appendChild(container)
    root = createRoot(container)
})

afterEach(() => {
    act(() => root.unmount())
    queryClient.clear()
    container.remove()
    vi.unstubAllGlobals()
})

const settle = async () => {
    await act(async () => {
        await new Promise((resolve) => setTimeout(resolve, 20))
    })
}
const mount = async () => {
    await act(async () => root.render(<App />))
    await settle()
    await settle()
}

test('renders the existing dashboard using installation-scoped backend reads and the SARA proxy', async () => {
    await mount()
    expect(container.textContent).toContain('Test installation')
    expect(container.textContent).toContain('Planned missions for the next 24 hours')
    expect(container.textContent).not.toContain('Device dashboard setup')
    const urls = fetchMock.mock.calls.map(([url]) => new URL(String(url)))
    expect(urls.map((url) => url.pathname)).toEqual(
        expect.arrayContaining([
            '/installations',
            '/robots/installation-code/test',
            '/inspectionAreas/installation/test',
            '/missions/definitions',
            '/missions/definitions/auto-scheduled',
            '/missions/runs',
            '/dashboard/sara/api/inspection-record',
        ])
    )
    for (const url of urls.filter((url) =>
        ['/missions/definitions', '/missions/runs', '/dashboard/sara/api/inspection-record'].includes(url.pathname)
    ))
        expect(url.searchParams.get('InstallationCode')).toBe('test')
    expect(hubOptions.mock.lastCall?.[0]).toBe('https://backend.example/hub/device')
    expect(container.querySelector('a[href*="mission-control"]')).toBeNull()
    expect(container.querySelector('[aria-label="Send feedback"]')).toBeNull()
})

test('installation selection opens the dashboard and its forget action clears the session', async () => {
    window.history.replaceState(null, '', '/flotilla/device')
    await mount()
    await act(async () => container.querySelector<HTMLAnchorElement>('a')!.click())
    await settle()
    expect(window.location.pathname).toBe('/flotilla/test/dashboard')
    expect(container.textContent).toContain('Test installation')
    const forget = [...container.querySelectorAll('button')].find(
        (button) => button.textContent === 'Forget device credential'
    )
    expect(forget).toBeDefined()
    await act(async () => forget!.click())
    expect(container.textContent).toContain('Device dashboard setup')
    expect(container.textContent).not.toContain('Test installation')
    expect(window.location.pathname).toBe('/flotilla/device')
    expect(window.localStorage.getItem(deviceStorageKey)).toBeNull()
    expect(queryClient.getQueryCache().getAll()).toHaveLength(0)
})

test.each(['/flotilla/test/mission-control', '/flotilla/not-permitted/dashboard'])(
    'confines device navigation from %s to setup',
    async (path) => {
        window.history.replaceState(null, '', path)
        await mount()
        expect(window.location.pathname).toBe('/flotilla/device')
        expect(container.textContent).toContain('Choose dashboard installation')
        expect(container.querySelector('a')?.getAttribute('href')).toBe('/flotilla/test/dashboard')
        expect(fetchMock).toHaveBeenCalledTimes(1)
        expect(hubOptions).not.toHaveBeenCalled()
    }
)

test('revocation removes displayed dashboard data and the shared query cache', async () => {
    await mount()
    expect(container.textContent).toContain('Test installation')
    inspectionStatus = 403
    await act(async () => {
        await queryClient.invalidateQueries({ queryKey: ['fetchInspectionListData'] })
    })
    await settle()
    expect(container.textContent).not.toContain('Test installation')
    expect(container.textContent).not.toContain('Planned missions')
    expect(container.textContent).toContain('Ask an administrator for a new credential')
    expect(queryClient.getQueryCache().getAll()).toHaveLength(0)
    expect(window.localStorage.getItem(deviceStorageKey)).toBeNull()
})

test('failed dashboard reads do not display a successful empty dashboard', async () => {
    missionStatus = 503
    await mount()
    expect(container.textContent).toContain('Dashboard data is unavailable or stale')
    expect(container.textContent).not.toContain('There are no alert messages here')
    expect(window.localStorage.getItem(deviceStorageKey)).toBe('device-test-credential')
})
