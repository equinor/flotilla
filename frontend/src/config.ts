const globalVars = window as any

const getEnvVariable = (name: string): string => {
    const value = import.meta.env[name]
    if (value === undefined) {
        console.warn('Environment variable named "' + name + '" undefined. Attempting to use global variable.')
        const globalValue = globalVars[name]

        // If global value equals its placeholder value 'placeholderValue', it is considered undefined
        const placeholderValue: string = '${' + name + '}'

        if (globalValue === placeholderValue || globalValue === undefined)
            throw new Error(
                `Global variable "${name}" is not set. Verify that your .env file is up to date with .env.example`
            )
        else return globalValue as string
    } else return value as string
}

// An optional variable is unset when it is missing, empty, or still holds the
// placeholder that run_nginx.sh substitutes.
const getOptionalEnvVariable = (name: string): string | undefined => {
    const value = import.meta.env[name] ?? globalVars[name]
    if (typeof value !== 'string' || value === '' || value === '${' + name + '}') return undefined
    return value
}

export const config = {
    BACKEND_URL: getEnvVariable('VITE_BACKEND_URL'),
    SARA_URL: getEnvVariable('VITE_SARA_URL'),
    SARA_API_SCOPE: getEnvVariable('VITE_SARA_API_SCOPE'),
    BACKEND_API_SCOPE: getEnvVariable('VITE_BACKEND_API_SCOPE'),
    BACKEND_API_SIGNALR_URL: getEnvVariable('VITE_BACKEND_URL') + '/hub',
    FRONTEND_URL: getEnvVariable('VITE_FRONTEND_URL'),
    FRONTEND_BASE_ROUTE: getEnvVariable('VITE_FRONTEND_BASE_ROUTE'),
    AD_CLIENT_ID: getEnvVariable('VITE_AD_CLIENT_ID'),
    AD_TENANT_ID: getEnvVariable('VITE_AD_TENANT_ID'),
    AUTH_AUTHORITY: getOptionalEnvVariable('VITE_AUTH_AUTHORITY'),
    ENVIRONMENT: getOptionalEnvVariable('VITE_ENVIRONMENT'),
}
