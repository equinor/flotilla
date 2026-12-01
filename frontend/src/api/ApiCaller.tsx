import { ApiError } from './ApiError'
/** Implements the request sent to the backend api. */

type GetAccessToken = () => Promise<string>

export class BackendAPICaller {
    private readonly getAccessToken: GetAccessToken
    private readonly baseUrl: string

    constructor(
        getAccessToken: GetAccessToken,
        baseUrl: string,
        private readonly options: { device?: boolean; onResponse?: (status: number) => void } = {}
    ) {
        this.getAccessToken = getAccessToken
        this.baseUrl = baseUrl
    }

    private async initializeRequest<T>(
        method: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE',
        body?: T,
        contentType?: string,
        opts?: { headers?: Record<string, string>; signal?: AbortSignal }
    ): Promise<RequestInit> {
        const token = await this.getAccessToken()

        const headers: Record<string, string> = {
            Authorization: `Bearer ${token}`,
            ...(opts?.headers ?? {}),
        }

        if (contentType) headers['content-type'] = contentType
        else if (body !== undefined) headers['content-type'] = 'application/json'

        const init: RequestInit = {
            method,
            headers,
            mode: 'cors',
            signal: opts?.signal,
            ...(this.options.device ? ({ redirect: 'error', credentials: 'omit', cache: 'no-store' } as const) : {}),
        }

        if (body !== undefined) init.body = JSON.stringify(body)
        return init
    }

    private async fetchResponse(url: string, init: RequestInit): Promise<Response> {
        if (this.options.device && init.method !== 'GET') throw new Error('Device dashboards are read-only')
        let response: Response
        try {
            response = await fetch(url, init)
        } catch (error) {
            await this.checkDeviceSession(init)
            if (!init.signal?.aborted) this.options.onResponse?.(0)
            throw error
        }
        await this.checkDeviceSession(init)
        this.options.onResponse?.(response.status)
        return response
    }

    private async checkDeviceSession(init: RequestInit) {
        if (
            this.options.device &&
            new Headers(init.headers).get('Authorization') !== `Bearer ${await this.getAccessToken()}`
        )
            throw new Error('Device session changed while loading data')
    }

    private async query<TBody, TContent>(
        method: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE',
        path: string,
        body?: TBody,
        contentType?: string,
        opts?: { headers?: Record<string, string>; signal?: AbortSignal }
    ): Promise<{ content: TContent; headers: Headers }> {
        const url = `${this.baseUrl}/${path}`

        let init = await this.initializeRequest(method, body, contentType, opts)
        let response = await this.fetchResponse(url, init)

        // Retry once on 401 with a freshly acquired token (new headers)
        if (response.status === 401 && !this.options.device) {
            init = await this.initializeRequest(method, body, contentType, opts)
            response = await this.fetchResponse(url, init)
        }

        if (!response.ok) throw ApiError.fromCode(response.status, response.statusText, await response.text())

        let responseContent: any = ''
        // Status code 204 means no content
        if (response.status !== 204) {
            responseContent = await response.json().catch((e) => {
                throw new Error(`Error getting json from response: ${e}`)
            })
        }
        await this.checkDeviceSession(init)
        return { content: responseContent as TContent, headers: response.headers }
    }

    GET<TContent>(
        path: string,
        contentType?: string,
        opts?: { headers?: Record<string, string>; signal?: AbortSignal }
    ) {
        return this.query<never, TContent>('GET', path, undefined, contentType, opts)
    }

    POST<TBody, TContent>(
        path: string,
        body: TBody,
        contentType?: string,
        opts?: { headers?: Record<string, string>; signal?: AbortSignal }
    ) {
        return this.query<TBody, TContent>('POST', path, body, contentType, opts)
    }

    PUT<TBody, TContent>(
        path: string,
        body?: TBody,
        contentType?: string,
        opts?: { headers?: Record<string, string>; signal?: AbortSignal }
    ) {
        return this.query<TBody, TContent>('PUT', path, body, contentType, opts)
    }

    PATCH<TBody, TContent>(
        path: string,
        body?: TBody,
        contentType?: string,
        opts?: { headers?: Record<string, string>; signal?: AbortSignal }
    ) {
        return this.query<TBody, TContent>('PATCH', path, body, contentType, opts)
    }

    DELETE<TBody, TContent>(
        path: string,
        body?: TBody,
        contentType?: string,
        opts?: { headers?: Record<string, string>; signal?: AbortSignal }
    ) {
        return this.query<TBody, TContent>('DELETE', path, body, contentType, opts)
    }

    GET_BLOB(path: string, opts?: { headers?: Record<string, string>; signal?: AbortSignal }) {
        return this.queryBlob(path, opts)
    }

    private async queryBlob(
        path: string,
        opts?: { headers?: Record<string, string>; signal?: AbortSignal }
    ): Promise<{ content: Blob; headers: Headers }> {
        const url = `${this.baseUrl}/${path}`

        let init = await this.initializeRequest('GET', undefined, undefined, opts)
        let response = await this.fetchResponse(url, init)

        // Retry once on 401 with fresh headers/token
        if (response.status === 401 && !this.options.device) {
            init = await this.initializeRequest('GET', undefined, undefined, opts)
            response = await this.fetchResponse(url, init)
        }

        if (!response.ok) {
            throw ApiError.fromCode(response.status, response.statusText, await response.text())
        }

        const content = await response.blob()
        await this.checkDeviceSession(init)
        return { content, headers: response.headers }
    }
}
