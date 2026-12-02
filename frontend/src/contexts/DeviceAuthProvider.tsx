import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import { Button, TextField, Typography } from '@equinor/eds-core-react'
import styled from 'styled-components'
import { config } from 'config'
import { AuthContext } from './AuthContext'
import { useLanguageContext } from './LanguageContext'
import { ContentCard } from 'components/Styles/StyledComponents'
import { BackendAPICaller } from 'api/ApiCaller'
import { deviceStorageKey, deviceSetupPath, readDeviceMode } from './DeviceSession'

interface DeviceRoles {
    isAdmin: false
    installationRoles: { installationCode: string; hasWriteAccess: false }[]
}

const isDeviceRoles = (value: unknown): value is DeviceRoles => {
    if (typeof value !== 'object' || value === null || !('isAdmin' in value) || value.isAdmin !== false) return false
    return (
        'installationRoles' in value &&
        Array.isArray(value.installationRoles) &&
        value.installationRoles.length > 0 &&
        value.installationRoles.every(
            (role: unknown) =>
                typeof role === 'object' &&
                role !== null &&
                'installationCode' in role &&
                typeof role.installationCode === 'string' &&
                role.installationCode.length > 0 &&
                'hasWriteAccess' in role &&
                role.hasWriteAccess === false
        )
    )
}

const Setup = styled(ContentCard)`
    max-width: 40rem;
    margin: 3rem auto;
    display: flex;
    flex-direction: column;
    gap: 1rem;
`

export const DeviceAuthProvider = ({
    initial,
    onSessionCleared,
    children,
}: {
    initial: ReturnType<typeof readDeviceMode>
    onSessionCleared: () => void
    children: React.ReactNode
}) => {
    const { TranslateText } = useLanguageContext()
    const credentialRef = useRef<string | null>(null)
    const generation = useRef(0)
    const [roles, setRoles] = useState<DeviceRoles | null>(null)
    const [credential, setCredential] = useState('')
    const [error, setError] = useState(initial.error)
    const [busy, setBusy] = useState(!!initial.credential)
    const [unavailable, setUnavailable] = useState(false)
    const [savedCredential, setSavedCredential] = useState(initial.credential)

    const invalidate = useCallback(() => {
        generation.current++
        credentialRef.current = null
    }, [])

    const disconnect = useCallback(
        (message = '', removeStored = true) => {
            invalidate()
            setRoles(null)
            setCredential('')
            setSavedCredential(null)
            setBusy(false)
            setUnavailable(false)
            onSessionCleared()
            let storageError = false
            if (removeStored) {
                try {
                    window.localStorage.removeItem(deviceStorageKey)
                } catch {
                    storageError = true
                }
            }
            setError(
                storageError
                    ? 'Could not forget the saved credential. Clear browser data for this site before leaving this device.'
                    : message
            )
            window.history.replaceState(null, '', deviceSetupPath)
        },
        [onSessionCleared, invalidate]
    )

    const onDeviceResponse = useCallback(
        (status: number) => {
            if (status === 401 || status === 403) {
                disconnect(
                    'Device access expired, was revoked, or is not allowed. Ask an administrator for a new credential.'
                )
            } else if (status === 0 || status >= 400) {
                setUnavailable(true)
            }
        },
        [disconnect]
    )

    const validate = useCallback(
        (candidate: string, persist: boolean) => {
            const attempt = ++generation.current
            const api = new BackendAPICaller(async () => candidate, config.BACKEND_URL, {
                device: true,
                onResponse: (status) => {
                    if (attempt === generation.current && (status === 401 || status === 403)) onDeviceResponse(status)
                },
            })
            return api
                .GET<unknown>('auth/devices/me')
                .then(({ content }) => {
                    if (attempt !== generation.current) return
                    if (!isDeviceRoles(content)) throw new Error('Invalid device permissions')
                    if (persist) {
                        try {
                            window.localStorage.setItem(deviceStorageKey, candidate)
                        } catch {
                            setError('Could not save the credential. Enable browser storage and try again.')
                            return
                        }
                    }
                    credentialRef.current = candidate
                    onSessionCleared()
                    setRoles(content)
                    setCredential('')
                    setSavedCredential(candidate)
                    setUnavailable(false)
                })
                .catch(() => {
                    if (attempt === generation.current)
                        setError('Could not validate device access. Check connectivity and the credential, then retry.')
                })
                .finally(() => {
                    if (attempt === generation.current) setBusy(false)
                })
        },
        [onDeviceResponse, onSessionCleared]
    )

    useEffect(() => {
        if (initial.credential) void validate(initial.credential, false)
        return invalidate
    }, [initial.credential, validate, invalidate])

    const startValidation = (candidate: string, persist: boolean) => {
        setBusy(true)
        setError('')
        void validate(candidate, persist)
    }

    useEffect(() => {
        const changed = (event: StorageEvent) => {
            if (event.key === deviceStorageKey || event.key === null)
                disconnect('Device access changed in another tab. Reconnect this dashboard.', false)
        }
        window.addEventListener('storage', changed)
        return () => window.removeEventListener('storage', changed)
    }, [disconnect])

    const getBackendAccessToken = useCallback(async () => {
        const token = credentialRef.current
        if (!token) throw new Error('Device is disconnected')
        let saved: string | null
        try {
            saved = window.localStorage.getItem(deviceStorageKey)
        } catch (error) {
            disconnect('Browser storage is unavailable. Enable storage and retry.', false)
            throw error
        }
        if (saved !== token) {
            disconnect('Device access changed in another tab. Reconnect this dashboard.', false)
            throw new Error('Device credential changed')
        }
        return token
    }, [disconnect])

    const value = useMemo(
        () => ({
            isAuthenticated: !!roles,
            isDevice: true,
            getBackendAccessToken,
            getSaraAccessToken: async (): Promise<string> => {
                throw new Error('Device credentials must not be sent to SARA')
            },
            onDeviceResponse,
            disconnectDevice: () => disconnect(),
            deviceInstallationCodes: roles?.installationRoles.map((role) => role.installationCode) ?? [],
            deviceDataUnavailable: unavailable,
        }),
        [roles, getBackendAccessToken, onDeviceResponse, disconnect, unavailable]
    )

    return (
        <AuthContext.Provider value={value}>
            {roles ? (
                <>
                    {unavailable && (
                        <div role="alert">
                            {TranslateText('Dashboard data is unavailable or stale. Check connectivity and reload.')}
                            <Button onClick={() => window.location.reload()}>
                                {TranslateText('Reload dashboard')}
                            </Button>
                        </div>
                    )}
                    {children}
                </>
            ) : (
                <Setup>
                    <Typography variant="h1">{TranslateText('Device dashboard setup')}</Typography>
                    <Typography>
                        {TranslateText(
                            'Paste the credential supplied by an administrator. It is saved in this browser profile and is accessible to scripts on this site. Use a dedicated, trusted device.'
                        )}
                    </Typography>
                    {error && <Typography role="alert">{TranslateText(error)}</Typography>}
                    <form
                        onSubmit={(event) => {
                            event.preventDefault()
                            startValidation(credential.trim(), true)
                        }}
                    >
                        <TextField
                            id="device-credential"
                            label={TranslateText('Device credential')}
                            type="password"
                            autoComplete="off"
                            value={credential}
                            onChange={(event) => setCredential(event.target.value)}
                            disabled={busy}
                        />
                        <Button type="submit" disabled={busy || !credential.trim()}>
                            {TranslateText(busy ? 'Validating device access' : 'Connect dashboard')}
                        </Button>
                    </form>
                    {savedCredential && (
                        <Button disabled={busy} onClick={() => startValidation(savedCredential, false)}>
                            {TranslateText('Retry saved credential')}
                        </Button>
                    )}
                    <Button onClick={() => disconnect()}>{TranslateText('Forget device credential')}</Button>
                    <Button
                        disabled={busy}
                        onClick={() => {
                            try {
                                window.localStorage.removeItem(deviceStorageKey)
                                window.location.assign(`${config.FRONTEND_BASE_ROUTE.replace(/\/$/, '')}/`)
                            } catch {
                                setError(
                                    'Could not forget the saved credential. Clear browser data for this site before leaving this device.'
                                )
                            }
                        }}
                    >
                        {TranslateText('Employee sign in')}
                    </Button>
                </Setup>
            )}
        </AuthContext.Provider>
    )
}
