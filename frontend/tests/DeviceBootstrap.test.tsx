import { afterEach, beforeEach, expect, test, vi } from 'vitest'

const { readMode, createMsal, msal, render } = vi.hoisted(() => {
    const msal = {
        initialize: vi.fn().mockResolvedValue(undefined),
        handleRedirectPromise: vi.fn().mockResolvedValue(null),
        getAllAccounts: vi.fn().mockReturnValue([]),
        addEventCallback: vi.fn(),
    }
    return {
        readMode: vi.fn(),
        createMsal: vi.fn(function () {
            return msal
        }),
        msal,
        render: vi.fn(),
    }
})
vi.mock('contexts/DeviceSession', () => ({ readDeviceMode: readMode }))
vi.mock('../src/App', () => ({ default: () => null }))
vi.mock('react-dom/client', () => ({ default: { createRoot: () => ({ render }) } }))
vi.mock('api/AuthConfig', () => ({ msalConfig: {} }))
vi.mock('@azure/msal-browser', () => ({
    PublicClientApplication: createMsal,
    EventType: { LOGIN_SUCCESS: 'login' },
}))
vi.mock('@azure/msal-react', () => ({ MsalProvider: () => null }))

beforeEach(() => {
    vi.resetModules()
    vi.clearAllMocks()
    document.body.innerHTML = '<div id="root"></div>'
})
afterEach(() => {
    document.body.innerHTML = ''
})

test('device bootstrap never initializes MSAL or handles employee redirects', async () => {
    readMode.mockReturnValue({ enabled: true, credential: 'device', error: '' })
    await import('../src/index')
    expect(render).toHaveBeenCalledOnce()
    expect(createMsal).not.toHaveBeenCalled()
    expect(msal.handleRedirectPromise).not.toHaveBeenCalled()
})

test('employee bootstrap preserves MSAL initialization and redirect handling', async () => {
    readMode.mockReturnValue({ enabled: false, credential: null, error: '' })
    await import('../src/index')
    expect(msal.initialize).toHaveBeenCalledOnce()
    expect(msal.handleRedirectPromise).toHaveBeenCalledOnce()
    expect(render).toHaveBeenCalledOnce()
})
