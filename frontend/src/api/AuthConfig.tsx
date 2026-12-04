import { Configuration } from '@azure/msal-browser'
import { config } from 'config'
import { buildMsalConfig } from './MsalConfig'

export const msalConfig: Configuration = buildMsalConfig({
    clientId: config.AD_CLIENT_ID,
    tenantId: config.AD_TENANT_ID,
    redirectUri: config.FRONTEND_URL,
    authority: config.AUTH_AUTHORITY,
    environment: config.ENVIRONMENT,
})

export const backendLoginRequest = {
    scopes: [config.BACKEND_API_SCOPE],
}

export const saraLoginRequest = {
    scopes: [config.SARA_API_SCOPE],
}
