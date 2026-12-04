import { describe, expect, test } from 'vitest'
import { parseOptionalEnvValue } from 'utils/parseOptionalEnvValue'

const name = 'VITE_AUTH_AUTHORITY'

describe('parseOptionalEnvValue', () => {
    test.each([
        ['missing', undefined],
        ['empty', ''],
        ['still the run_nginx.sh placeholder', '${VITE_AUTH_AUTHORITY}'],
    ])('is unset when the value is %s', (_, value) => {
        expect(parseOptionalEnvValue(name, value)).toBeUndefined()
    })

    test.each(['https://login.example.com/realms/robotics', '${VITE_ENVIRONMENT}'])('keeps the value %s', (value) => {
        expect(parseOptionalEnvValue(name, value)).toBe(value)
    })
})
