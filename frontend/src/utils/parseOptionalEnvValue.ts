/**
 * An optional variable is unset when it is missing, empty, or still holds the
 * placeholder that run_nginx.sh substitutes.
 */
export const parseOptionalEnvValue = (name: string, value: unknown): string | undefined => {
    if (typeof value !== 'string' || value === '' || value === '${' + name + '}') return undefined
    return value
}
