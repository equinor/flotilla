import { describe, expect, test } from 'vitest'
import { ProtocolMode } from '@azure/msal-browser'
import { buildMsalConfig } from 'api/MsalConfig'

const settings = { clientId: 'client', tenantId: 'tenant', redirectUri: 'https://flotilla.example.com/' }
const authority = 'https://login.example.com:8443/realms/robotics'

describe('buildMsalConfig', () => {
    test('signs in at the Entra ID tenant when no authority is given', () => {
        const config = buildMsalConfig({ ...settings, environment: 'Production' })

        expect(config.auth.authority).toBe('https://login.microsoftonline.com/tenant')
        expect(config.system?.protocolMode).toBeUndefined()
    })

    test.each(['Local', 'IntegrationTest'])('speaks plain OpenID Connect to a given authority in %s', (environment) => {
        const config = buildMsalConfig({ ...settings, authority, environment })

        expect(config.auth.authority).toBe(authority)
        expect(config.auth.knownAuthorities).toEqual(['login.example.com:8443'])
        expect(config.system?.protocolMode).toBe(ProtocolMode.OIDC)
    })

    test.each(['Production', 'Staging', 'Development', 'local', undefined])(
        'refuses a given authority when the environment is %s',
        (environment) => {
            expect(() => buildMsalConfig({ ...settings, authority, environment })).toThrow('VITE_ENVIRONMENT')
        }
    )

    test('names the variable when the authority is not a URL', () => {
        expect(() => buildMsalConfig({ ...settings, authority: 'login.example.com', environment: 'Local' })).toThrow(
            'VITE_AUTH_AUTHORITY is not a valid URL'
        )
    })

    test('refuses an authority that is not served over HTTPS', () => {
        expect(() =>
            buildMsalConfig({ ...settings, authority: 'http://localhost:8080/realms/robotics', environment: 'Local' })
        ).toThrow('VITE_AUTH_AUTHORITY must be an https URL')
    })
})
