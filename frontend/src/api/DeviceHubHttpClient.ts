import { AbortError, HttpClient, HttpRequest, HttpResponse, TimeoutError } from '@microsoft/signalr'

// SignalR's default fetch client follows redirects and caches bearer tokens. Device
// credentials need a fixed destination and a live session check on every poll.
export class DeviceHubHttpClient extends HttpClient {
    constructor(
        private readonly hubUrl: string,
        private readonly getToken: () => Promise<string>,
        private readonly onResponse?: (status: number) => void
    ) {
        super()
    }

    async send(request: HttpRequest): Promise<HttpResponse> {
        const hub = new URL(this.hubUrl, window.location.origin)
        const url = new URL(request.url ?? '', window.location.origin)
        if (
            url.origin !== hub.origin ||
            (url.pathname !== hub.pathname && url.pathname !== `${hub.pathname}/negotiate`) ||
            url.searchParams.has('access_token')
        )
            throw new Error('Device hub requests must stay on the configured backend')
        if (request.abortSignal?.aborted) throw new AbortError()
        const controller = new AbortController()
        if (request.abortSignal) request.abortSignal.onabort = () => controller.abort()
        let timedOut = false
        const timeout = request.timeout
            ? window.setTimeout(() => {
                  timedOut = true
                  controller.abort()
              }, request.timeout)
            : undefined
        let responseReceived = false
        let token: string | undefined
        try {
            token = await this.getToken()
            const response = await fetch(url.href, {
                method: request.method,
                body: request.content || undefined,
                headers: {
                    ...request.headers,
                    ...(request.content
                        ? {
                              'Content-Type':
                                  typeof request.content === 'string'
                                      ? 'text/plain;charset=UTF-8'
                                      : 'application/octet-stream',
                          }
                        : {}),
                    Authorization: `Bearer ${token}`,
                },
                signal: controller.signal,
                credentials: 'omit',
                redirect: 'error',
                cache: 'no-store',
            })
            responseReceived = true
            if (token !== (await this.getToken())) throw new Error('Device session changed')
            this.onResponse?.(response.status)
            if (!response.ok) return new HttpResponse(response.status, response.statusText)
            const content =
                request.responseType === 'arraybuffer' ? await response.arrayBuffer() : await response.text()
            if (token !== (await this.getToken())) throw new Error('Device session changed')
            return new HttpResponse(response.status, response.statusText, content)
        } catch (error) {
            if (timedOut) throw new TimeoutError()
            if (controller.signal.aborted) throw new AbortError()
            if (!responseReceived && token === (await this.getToken())) this.onResponse?.(0)
            throw error
        } finally {
            window.clearTimeout(timeout)
            if (request.abortSignal) request.abortSignal.onabort = null
        }
    }
}
