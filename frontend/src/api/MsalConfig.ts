import { Configuration, ProtocolMode } from '@azure/msal-browser'

type AuthSettings = {
    clientId: string
    tenantId: string
    redirectUri: string
    authority?: string
    environment?: string
}

// The names of the backend's ASPNETCORE_ENVIRONMENT values.
const environmentsAllowingAnotherIssuer = ['Local', 'IntegrationTest']

const parseAuthority = (authority: string): URL => {
    let url: URL
    try {
        url = new URL(authority)
    } catch {
        throw new Error(`VITE_AUTH_AUTHORITY is not a valid URL: "${authority}"`)
    }
    if (url.protocol !== 'https:') {
        throw new Error(`VITE_AUTH_AUTHORITY must be an https URL, but is "${authority}"`)
    }
    return url
}

/**
 * Microsoft Entra ID by default. When `authority` is given, MSAL talks plain OpenID
 * Connect to that issuer instead, which is how the frontend runs against Keycloak.
 * MSAL only accepts an HTTPS authority, so anything else is refused here.
 *
 * Another issuer is for local development and the integration tests only. Given one
 * in any other environment, the frontend refuses to start rather than sign users in
 * somewhere unintended.
 */
export const buildMsalConfig = ({
    clientId,
    tenantId,
    redirectUri,
    authority,
    environment,
}: AuthSettings): Configuration => {
    const cache = { cacheLocation: 'sessionStorage' }

    if (!authority) {
        return {
            auth: { clientId, authority: 'https://login.microsoftonline.com/' + tenantId, redirectUri },
            cache,
        }
    }

    if (!environment || !environmentsAllowingAnotherIssuer.includes(environment)) {
        throw new Error(
            `VITE_AUTH_AUTHORITY is set, but VITE_ENVIRONMENT is "${environment ?? ''}". Signing in at an issuer ` +
                `other than Entra ID is only allowed when VITE_ENVIRONMENT is one of: ` +
                environmentsAllowingAnotherIssuer.join(', ')
        )
    }

    return {
        auth: { clientId, authority, knownAuthorities: [parseAuthority(authority).host], redirectUri },
        cache,
        system: { protocolMode: ProtocolMode.OIDC },
    }
}
