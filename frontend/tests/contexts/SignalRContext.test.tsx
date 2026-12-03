import { act, StrictMode, useEffect } from 'react'
import { createRoot, Root } from 'react-dom/client'
import { describe, expect, test, vi, beforeEach, afterEach } from 'vitest'

/**
 * A stand-in for a SignalR HubConnection that records handlers exactly the way
 * the real client does, so we can assert how many are attached to each event.
 */
class FakeHubConnection {
    handlers: Record<string, ((username: string, message: string) => void)[]> = {}
    state = 'Connected'
    closed: (error?: Error) => void = () => {}
    reconnecting: (error?: Error) => void = () => {}
    reconnected: () => void = () => {}

    on(event: string, handler: (username: string, message: string) => void) {
        this.handlers[event] = [...(this.handlers[event] ?? []), handler]
    }

    off(event: string, handler: (username: string, message: string) => void) {
        this.handlers[event] = (this.handlers[event] ?? []).filter((h) => h !== handler)
    }

    handlerCount(event: string) {
        return (this.handlers[event] ?? []).length
    }

    emit(event: string, message: string) {
        ;[...(this.handlers[event] ?? [])].forEach((h) => h('all', message))
    }

    start() {
        return Promise.resolve()
    }
    stop() {
        return Promise.resolve()
    }
    onclose(callback: (error?: Error) => void) {
        this.closed = callback
    }
    onreconnected(callback: () => void) {
        this.reconnected = callback
    }
    onreconnecting(callback: (error?: Error) => void) {
        this.reconnecting = callback
    }
}

const connection = new FakeHubConnection()
const pendingConnections: FakeHubConnection[] = []
const { withUrl, msalState } = vi.hoisted(() => ({
    withUrl: vi.fn(),
    msalState: { accounts: [{ username: 'test' }], inProgress: 'none' },
}))

vi.mock('@microsoft/signalr', async (importOriginal) => ({
    ...(await importOriginal<typeof import('@microsoft/signalr')>()),
    HubConnectionBuilder: class {
        withUrl(...args: unknown[]) {
            withUrl(...args)
            return this
        }
        withAutomaticReconnect() {
            return this
        }
        configureLogging() {
            return this
        }
        build() {
            return pendingConnections.shift() ?? connection
        }
    },
    HttpTransportType: { WebSockets: 1, ServerSentEvents: 2, LongPolling: 4 },
    HubConnectionState: { Connected: 'Connected' },
    LogLevel: { Critical: 6 },
}))

vi.mock('@azure/msal-react', () => ({
    useMsal: () => msalState,
}))

vi.mock('config', () => ({
    config: { BACKEND_API_SIGNALR_URL: 'http://localhost:8000/hub' },
}))

import { SignalRProvider, useSignalRContext } from 'contexts/SignalRContext'
import { unsubscribeAll } from 'utils/signalR'
import { AuthContext } from 'contexts/AuthContext'
import { AbortError } from '@microsoft/signalr'

const EVENT = 'Mission run updated'

let container: HTMLDivElement
let root: Root

beforeEach(() => {
    withUrl.mockClear()
    msalState.accounts = [{ username: 'test' }]
    connection.handlers = {}
    pendingConnections.length = 0
    container = document.createElement('div')
    document.body.appendChild(container)
    root = createRoot(container)
})

afterEach(() => {
    act(() => root.unmount())
    container.remove()
    vi.restoreAllMocks()
    vi.unstubAllGlobals()
})

const mount = async (element: React.ReactNode) => {
    await act(async () => {
        root.render(element)
    })
}

/** Mirrors how the real consumers subscribe: guard, subscribe, return cleanup. */
const Subscriber = ({ onMessage }: { onMessage?: (message: string) => void }) => {
    const { registerEvent, connectionReady } = useSignalRContext()
    useEffect(() => {
        if (!connectionReady) return
        return registerEvent(EVENT, (_username, message) => onMessage?.(message))
    }, [registerEvent, connectionReady, onMessage])
    return null
}

test('device connections use only LongPolling on /hub/device without an employee account', async () => {
    msalState.accounts = []
    await mount(
        <AuthContext.Provider
            value={{
                isAuthenticated: true,
                isDevice: true,
                getBackendAccessToken: async () => 'device-credential',
                getSaraAccessToken: async () => {
                    throw new Error('Forbidden')
                },
            }}
        >
            <SignalRProvider>
                <Subscriber />
            </SignalRProvider>
        </AuthContext.Provider>
    )
    expect(connection.handlerCount(EVENT)).toBe(1)
    const [url, options] = withUrl.mock.lastCall!
    expect(url).toBe('http://localhost:8000/hub/device')
    expect(options.transport).toBe(4)
    expect(options.withCredentials).toBe(false)
    expect(options.httpClient).toBeDefined()
    expect(await options.accessTokenFactory()).toBe('device-credential')
    expect(url).not.toContain('device-credential')
})

test('employee connections retain the standard hub and transport choices', async () => {
    await mount(
        <SignalRProvider>
            <Subscriber />
        </SignalRProvider>
    )
    const [url, options] = withUrl.mock.lastCall!
    expect(url).toBe('http://localhost:8000/hub')
    expect(options.transport).toBe(7)
    expect(options.httpClient).toBeUndefined()
})

test('a stopped startup cannot disable a healthy replacement connection', async () => {
    const stopped = new FakeHubConnection()
    const current = new FakeHubConnection()
    let rejectStart!: (error: Error) => void
    vi.spyOn(stopped, 'start').mockImplementation(
        () =>
            new Promise((_resolve, reject) => {
                rejectStart = reject
            })
    )
    pendingConnections.push(stopped, current)
    const report = vi.fn()
    await mount(
        <StrictMode>
            <AuthContext.Provider
                value={{
                    isAuthenticated: true,
                    isDevice: true,
                    getBackendAccessToken: async () => 'device-credential',
                    getSaraAccessToken: async () => '',
                    onDeviceResponse: report,
                }}
            >
                <SignalRProvider>
                    <Subscriber />
                </SignalRProvider>
            </AuthContext.Provider>
        </StrictMode>
    )
    expect(current.handlerCount(EVENT)).toBe(1)
    const stoppedClient = withUrl.mock.calls[0][1].httpClient
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response('', { status: 404 })))
    await act(async () => {
        rejectStart(new Error('The connection was stopped during negotiation.'))
        stopped.closed(new Error('Stopped during handshake'))
        stopped.reconnecting(new Error('Stopped poll'))
        await stoppedClient.send({ method: 'DELETE', url: 'http://localhost:8000/hub/device?id=old-connection' })
    })
    expect(report).not.toHaveBeenCalled()
    expect(current.handlerCount(EVENT)).toBe(1)
    act(() => current.reconnecting(new Error('Real outage')))
    expect(report).toHaveBeenCalledWith(0)
    expect(current.handlerCount(EVENT)).toBe(0)
})

test('recognizes cancellation by type even when the constructor is minified', async () => {
    class MinifiedAbort extends AbortError {}
    const current = new FakeHubConnection()
    vi.spyOn(current, 'start').mockRejectedValue(new MinifiedAbort('Stopped during negotiation'))
    pendingConnections.push(current)
    const report = vi.fn()
    await mount(
        <AuthContext.Provider
            value={{
                isAuthenticated: true,
                isDevice: true,
                getBackendAccessToken: async () => 'device-credential',
                getSaraAccessToken: async () => '',
                onDeviceResponse: report,
            }}
        >
            <SignalRProvider>
                <Subscriber />
            </SignalRProvider>
        </AuthContext.Provider>
    )
    expect(report).not.toHaveBeenCalled()
})

test('unmount stops the latest visibility-recovery connection rather than the original', async () => {
    const original = new FakeHubConnection()
    const replacement = new FakeHubConnection()
    const stopOriginal = vi.spyOn(original, 'stop')
    const stopReplacement = vi.spyOn(replacement, 'stop')
    pendingConnections.push(original, replacement)
    await mount(
        <SignalRProvider>
            <Subscriber />
        </SignalRProvider>
    )
    original.state = 'Disconnected'
    vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('visible')
    await act(async () => document.dispatchEvent(new Event('visibilitychange')))
    expect(stopOriginal).toHaveBeenCalledOnce()
    await mount(<></>)
    expect(stopReplacement).toHaveBeenCalledOnce()
})

describe('registerEvent', () => {
    test('attaches exactly one handler and removes it on unmount', async () => {
        await mount(
            <SignalRProvider>
                <Subscriber />
            </SignalRProvider>
        )
        expect(connection.handlerCount(EVENT)).toBe(1)

        await act(async () => {
            root.render(<></>)
        })
        expect(connection.handlerCount(EVENT)).toBe(0)
    })

    test('does not accumulate handlers when an ancestor of the provider re-renders', async () => {
        // The bug this guards: registerEvent used to be a new function on every
        // provider render, and it is listed in every consumer's effect dependencies,
        // so each ancestor re-render attached another handler that was never removed.
        // Before the fix this reached 6 handlers after five re-renders.
        const Ancestor = ({ tick }: { tick: number }) => (
            <SignalRProvider>
                <Subscriber />
                <span>{tick}</span>
            </SignalRProvider>
        )

        await mount(<Ancestor tick={0} />)
        expect(connection.handlerCount(EVENT)).toBe(1)

        // Re-render the tree above the provider now that the connection is ready.
        for (let i = 1; i <= 5; i++) {
            await mount(<Ancestor tick={i} />)
        }

        expect(connection.handlerCount(EVENT)).toBe(1)
    })

    test('does not accumulate handlers across repeated mounts and unmounts', async () => {
        // Mirrors navigating between missions: MissionPage subscribes on mount.
        for (let i = 0; i < 5; i++) {
            await mount(
                <SignalRProvider>
                    <Subscriber />
                </SignalRProvider>
            )
            expect(connection.handlerCount(EVENT)).toBe(1)
            await act(async () => {
                root.render(<></>)
            })
        }
        expect(connection.handlerCount(EVENT)).toBe(0)
    })

    test('a delivered message reaches the handler exactly once', async () => {
        const received: string[] = []
        await mount(
            <SignalRProvider>
                <Subscriber onMessage={(m) => received.push(m)} />
            </SignalRProvider>
        )

        act(() => connection.emit(EVENT, '{"id":"abc"}'))

        expect(received).toEqual(['{"id":"abc"}'])
    })

    test('messages with the literal string null are dropped', async () => {
        const received: string[] = []
        await mount(
            <SignalRProvider>
                <Subscriber onMessage={(m) => received.push(m)} />
            </SignalRProvider>
        )

        act(() => connection.emit(EVENT, 'null'))

        expect(received).toEqual([])
    })

    test('several subscribers on one event each receive the message once', async () => {
        const a: string[] = []
        const b: string[] = []
        await mount(
            <SignalRProvider>
                <Subscriber onMessage={(m) => a.push(m)} />
                <Subscriber onMessage={(m) => b.push(m)} />
            </SignalRProvider>
        )
        expect(connection.handlerCount(EVENT)).toBe(2)

        act(() => connection.emit(EVENT, 'x'))

        expect(a).toEqual(['x'])
        expect(b).toEqual(['x'])
    })
})

describe('unsubscribeAll', () => {
    test('invokes every unsubscribe function once', () => {
        const calls: string[] = []
        const cleanup = unsubscribeAll([() => calls.push('a'), () => calls.push('b'), () => calls.push('c')])

        expect(calls).toEqual([])
        cleanup()
        expect(calls).toEqual(['a', 'b', 'c'])
    })
})
