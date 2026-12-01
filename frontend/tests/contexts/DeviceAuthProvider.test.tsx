import { act, useContext, useEffect } from 'react'
import { createRoot, Root } from 'react-dom/client'
import { QueryClient } from '@tanstack/react-query'
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest'
import { AuthProvider } from 'contexts/AuthProvider'
import { AuthContext } from 'contexts/AuthContext'
import { deviceStorageKey } from 'contexts/DeviceSession'
import { useBackendApi } from 'api/UseBackendApi'
import { useSaraApi } from 'api/UseSaraApi'

const msal = vi.hoisted(() => ({
    instance: {
        getActiveAccount: vi.fn(),
        loginRedirect: vi.fn(),
        acquireTokenSilent: vi.fn(),
        acquireTokenRedirect: vi.fn(),
    },
    accounts: [] as { username: string }[],
    inProgress: 'none',
}))
vi.mock('@azure/msal-react', () => ({ useMsal: () => msal }))
vi.mock('api/AuthConfig', () => ({
    backendLoginRequest: { scopes: ['backend'] },
    saraLoginRequest: { scopes: ['sara'] },
}))
vi.mock('config', () => ({
    config: {
        BACKEND_URL: 'https://backend.example',
        SARA_URL: 'https://sara.example',
        FRONTEND_BASE_ROUTE: '/flotilla',
    },
}))
vi.mock('contexts/LanguageContext', () => ({
    useLanguageContext: () => ({ TranslateText: (text: string) => text }),
}))

const roles = { isAdmin: false, installationRoles: [{ installationCode: 'test', hasWriteAccess: false }] }
const fetchMock = vi.fn<typeof fetch>()
const cache = new QueryClient()
const clearSession = vi.fn(() => cache.clear())
let root: Root
let container: HTMLDivElement
let auth: React.ContextType<typeof AuthContext>
let backend: ReturnType<typeof useBackendApi>
let sara: ReturnType<typeof useSaraApi>

const Probe = () => {
    const currentAuth = useContext(AuthContext)
    const currentBackend = useBackendApi()
    const currentSara = useSaraApi()
    useEffect(() => {
        auth = currentAuth
        backend = currentBackend
        sara = currentSara
    }, [currentAuth, currentBackend, currentSara])
    return <span>{currentAuth.isAuthenticated ? 'Authenticated dashboard' : 'Not authenticated'}</span>
}

const mount = async () => {
    await act(async () => {
        root.render(
            <AuthProvider onSessionCleared={clearSession}>
                <Probe />
            </AuthProvider>
        )
    })
}

const enterCredential = async (value: string) => {
    const input = container.querySelector<HTMLInputElement>('input[type=password]')!
    expect(input).not.toBeNull()
    await act(async () => {
        Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')!.set!.call(input, value)
        input.dispatchEvent(new Event('input', { bubbles: true }))
    })
}

const submit = async () => {
    await act(async () => {
        container.querySelector('form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }))
    })
}

beforeEach(() => {
    vi.stubGlobal('IS_REACT_ACT_ENVIRONMENT', true)
    vi.stubGlobal('fetch', fetchMock)
    vi.clearAllMocks()
    msal.instance.getActiveAccount.mockReturnValue(null)
    msal.instance.acquireTokenSilent.mockImplementation(async ({ scopes }: { scopes: string[] }) => ({
        accessToken: `${scopes[0]}-user-token`,
    }))
    msal.accounts = []
    fetchMock.mockReset()
    window.localStorage.clear()
    window.history.replaceState(null, '', '/flotilla/device')
    container = document.createElement('div')
    document.body.appendChild(container)
    root = createRoot(container)
})

afterEach(() => {
    act(() => root.unmount())
    container.remove()
    cache.clear()
    vi.restoreAllMocks()
    vi.unstubAllGlobals()
})

describe('device enrollment and persistence', () => {
    test('does not redirect to MSAL and saves only after server validation', async () => {
        let respond!: (value: Response) => void
        fetchMock.mockImplementationOnce(
            () =>
                new Promise((resolve) => {
                    respond = resolve
                })
        )
        await mount()
        expect(msal.instance.loginRedirect).not.toHaveBeenCalled()
        await enterCredential('  opaque-credential  ')
        await submit()
        expect(window.localStorage.getItem(deviceStorageKey)).toBeNull()
        expect(container.textContent).not.toContain('Authenticated dashboard')
        expect(fetchMock).toHaveBeenCalledWith(
            'https://backend.example/auth/devices/me',
            expect.objectContaining({
                headers: { Authorization: 'Bearer opaque-credential' },
                redirect: 'error',
                credentials: 'omit',
            })
        )
        await act(async () => respond(Response.json(roles)))
        expect(window.localStorage.getItem(deviceStorageKey)).toBe('opaque-credential')
        expect(container.textContent).toContain('Authenticated dashboard')
        expect(auth.deviceInstallationCodes).toEqual(['test'])
        expect(msal.instance.acquireTokenSilent).not.toHaveBeenCalled()
    })

    test('restores device mode on a dashboard URL without employee login', async () => {
        window.history.replaceState(null, '', '/flotilla/test/dashboard')
        window.localStorage.setItem(deviceStorageKey, 'saved-device')
        fetchMock.mockResolvedValueOnce(Response.json(roles))
        await mount()
        expect(auth.isDevice).toBe(true)
        expect(await auth.getBackendAccessToken()).toBe('saved-device')
        expect(msal.instance.loginRedirect).not.toHaveBeenCalled()
    })

    test('the explicit device entry route does not reuse an employee account', async () => {
        msal.accounts = [{ username: 'employee' }]
        await mount()
        expect(container.textContent).toContain('Device dashboard setup')
        expect(container.textContent).not.toContain('Authenticated dashboard')
        expect(msal.instance.acquireTokenSilent).not.toHaveBeenCalled()
    })

    test.each([401, 403])('rejects invalid credentials (%s) without persisting or retrying', async (status) => {
        fetchMock.mockResolvedValue(new Response('', { status }))
        await mount()
        await enterCredential('invalid-device')
        await submit()
        expect(window.localStorage.getItem(deviceStorageKey)).toBeNull()
        expect(fetchMock).toHaveBeenCalledTimes(1)
        expect(container.textContent).toContain('Ask an administrator for a new credential')
        expect(container.textContent).not.toContain('Authenticated dashboard')
    })

    test('rejects an invalid permissions payload', async () => {
        fetchMock.mockResolvedValue(Response.json({ isAdmin: true, installationRoles: [] }))
        await mount()
        await enterCredential('invalid-permissions')
        await submit()
        expect(window.localStorage.getItem(deviceStorageKey)).toBeNull()
        expect(container.textContent).toContain('Could not validate device access')
    })

    test('does not authenticate when browser persistence fails', async () => {
        fetchMock.mockResolvedValue(Response.json(roles))
        await mount()
        vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
            throw new Error('Storage disabled')
        })
        await enterCredential('cannot-save')
        await submit()
        expect(container.textContent).toContain('Could not save the credential')
        expect(container.textContent).not.toContain('Authenticated dashboard')
    })

    test('surfaces storage read failures instead of redirecting to employee login', async () => {
        window.history.replaceState(null, '', '/flotilla/test/dashboard')
        vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
            throw new Error('Storage disabled')
        })
        await mount()
        expect(container.textContent).toContain('Browser storage is unavailable')
        expect(msal.instance.loginRedirect).not.toHaveBeenCalled()
    })
})

describe('device request lifecycle', () => {
    const restore = async () => {
        window.localStorage.setItem(deviceStorageKey, 'saved-device')
        fetchMock.mockResolvedValueOnce(Response.json(roles))
        await mount()
        cache.setQueryData(['sensitive-data'], { value: 'cached' })
    }

    test.each([401, 403])('clears persisted session, cache and displayed data on %s', async (status) => {
        await restore()
        const getToken = auth.getBackendAccessToken
        fetchMock.mockResolvedValueOnce(new Response('', { status }))
        await act(async () => {
            await expect(backend.getInstallations()).rejects.toMatchObject({ statusCode: status })
        })
        expect(window.localStorage.getItem(deviceStorageKey)).toBeNull()
        expect(cache.getQueryData(['sensitive-data'])).toBeUndefined()
        expect(container.textContent).not.toContain('Authenticated dashboard')
        expect(container.textContent).toContain('Ask an administrator for a new credential')
        expect(window.location.pathname).toBe('/flotilla/device')
        await expect(getToken()).rejects.toThrow('disconnected')
    })

    test('keeps session and cache on transient errors but shows stale/unavailable explicitly', async () => {
        await restore()
        fetchMock.mockRejectedValueOnce(new TypeError('Network unavailable'))
        await act(async () => {
            await expect(backend.getInstallations()).rejects.toThrow()
        })
        expect(window.localStorage.getItem(deviceStorageKey)).toBe('saved-device')
        expect(cache.getQueryData(['sensitive-data'])).toBeDefined()
        expect(container.textContent).toContain('Dashboard data is unavailable or stale')
    })

    test('routes SARA through the backend proxy and never acquires an employee token', async () => {
        await restore()
        fetchMock.mockResolvedValueOnce(Response.json({ items: [] }))
        await sara.getSaraData(null, 'test')
        const [url, options] = fetchMock.mock.lastCall!
        expect(url).toBe(
            'https://backend.example/dashboard/sara/api/inspection-record?InstallationCode=test&PageSize=200'
        )
        expect(new Headers(options?.headers).get('Authorization')).toBe('Bearer saved-device')
        expect(options?.redirect).toBe('error')
        expect(msal.instance.acquireTokenSilent).not.toHaveBeenCalled()
        await expect(auth.getSaraAccessToken()).rejects.toThrow('must not be sent to SARA')
    })

    test('a not-yet-created SARA detail does not disable the dashboard', async () => {
        await restore()
        fetchMock.mockResolvedValueOnce(new Response('', { status: 404 }))
        await act(async () => {
            await expect(sara.getSaraDataByInspectionId('pending-analysis')).rejects.toMatchObject({ statusCode: 404 })
        })
        expect(container.textContent).toContain('Authenticated dashboard')
        expect(container.textContent).not.toContain('Dashboard data is unavailable or stale')
    })

    test('cross-tab logout clears data and rejects in-flight responses', async () => {
        await restore()
        let respond!: (value: Response) => void
        fetchMock.mockImplementationOnce(
            () =>
                new Promise((resolve) => {
                    respond = resolve
                })
        )
        const pending = backend.getInstallations()
        const rejected = expect(pending).rejects.toThrow('disconnected')
        await act(async () => {
            window.localStorage.removeItem(deviceStorageKey)
            window.dispatchEvent(new StorageEvent('storage', { key: deviceStorageKey, newValue: null }))
        })
        respond(Response.json([]))
        await rejected
        expect(cache.getQueryData(['sensitive-data'])).toBeUndefined()
        expect(container.textContent).not.toContain('Authenticated dashboard')
        expect(container.textContent).toContain('Device access changed in another tab')
    })

    test('cross-tab logout prevents a pending enrollment from saving its credential', async () => {
        let respond!: (value: Response) => void
        fetchMock.mockImplementationOnce(
            () =>
                new Promise((resolve) => {
                    respond = resolve
                })
        )
        await mount()
        await enterCredential('pending-device')
        await submit()
        await act(async () => {
            window.dispatchEvent(new StorageEvent('storage', { key: deviceStorageKey, newValue: null }))
            respond(Response.json(roles))
        })
        expect(window.localStorage.getItem(deviceStorageKey)).toBeNull()
        expect(container.textContent).not.toContain('Authenticated dashboard')
    })

    test('forget invalidates access even if storage removal fails, with an actionable warning', async () => {
        await restore()
        const getToken = auth.getBackendAccessToken
        vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(() => {
            throw new Error('Storage disabled')
        })
        await act(async () => auth.disconnectDevice?.())
        expect(container.textContent).toContain('Clear browser data for this site')
        expect(cache.getQueryData(['sensitive-data'])).toBeUndefined()
        await expect(getToken()).rejects.toThrow('disconnected')
    })
})

describe('employee mode', () => {
    test('preserves login redirects when not in device mode', async () => {
        window.history.replaceState(null, '', '/flotilla/')
        await mount()
        expect(msal.instance.loginRedirect).toHaveBeenCalledOnce()
        expect(auth.isDevice).toBeUndefined()
        expect(fetchMock).not.toHaveBeenCalled()
    })

    test('preserves employee token acquisition and direct SARA requests', async () => {
        window.history.replaceState(null, '', '/flotilla/test/dashboard')
        msal.accounts = [{ username: 'employee' }]
        await mount()
        fetchMock.mockResolvedValueOnce(Response.json({ items: [] }))
        await sara.getSaraData(null, 'test')
        const [url, options] = fetchMock.mock.lastCall!
        expect(url).toBe('https://sara.example/api/inspection-record?InstallationCode=test&PageSize=200')
        expect(new Headers(options?.headers).get('Authorization')).toBe('Bearer sara-user-token')
        expect(await auth.getBackendAccessToken()).toBe('backend-user-token')
        expect(msal.instance.loginRedirect).not.toHaveBeenCalled()
    })
})
