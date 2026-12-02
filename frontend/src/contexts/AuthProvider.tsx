import { useMsal } from '@azure/msal-react'
import { useCallback, useEffect, useMemo, useState } from 'react'
import { InteractionStatus } from '@azure/msal-browser'
import { backendLoginRequest, saraLoginRequest } from 'api/AuthConfig'
import { AuthContext } from './AuthContext'
import { InteractionRequiredAuthError } from '@azure/msal-browser'
import { DeviceAuthProvider } from './DeviceAuthProvider'
import { readDeviceMode } from './DeviceSession'

type Props = {
    children?: React.ReactNode
}

export const AuthProvider = ({
    children,
    onSessionCleared,
    initialDeviceMode,
}: Props & { onSessionCleared: () => void; initialDeviceMode?: ReturnType<typeof readDeviceMode> }) => {
    const [deviceMode] = useState(() => initialDeviceMode ?? readDeviceMode())
    return deviceMode.enabled ? (
        <DeviceAuthProvider initial={deviceMode} onSessionCleared={onSessionCleared}>
            {children}
        </DeviceAuthProvider>
    ) : (
        <UserAuthProvider>{children}</UserAuthProvider>
    )
}

const UserAuthProvider = ({ children }: Props) => {
    const { instance, accounts, inProgress } = useMsal()

    const isAuthenticated = !!(instance.getActiveAccount() ?? accounts[0])

    const getBackendAccessToken = useCallback(async () => {
        const account = instance.getActiveAccount() ?? accounts[0]
        if (!account) throw new Error('No signed-in account found.')

        try {
            const resp = await instance.acquireTokenSilent({ ...backendLoginRequest, account })
            return resp.accessToken
        } catch (e: any) {
            // 1) If MSAL is already doing an interactive flow, do NOT start another
            if (e?.errorCode === 'interaction_in_progress' || inProgress !== 'none') {
                throw e
            }

            // 2) If an interactive login/consent is required, trigger redirect once
            const interactionRequired =
                e instanceof InteractionRequiredAuthError ||
                e?.errorCode === 'interaction_required' ||
                e?.errorCode === 'consent_required' ||
                e?.errorCode === 'login_required'

            if (interactionRequired) {
                await instance.acquireTokenRedirect({ ...backendLoginRequest, account })
                // Redirect navigates away; this is mostly to satisfy TS control flow
                throw e
            }

            // 3) Otherwise bubble up
            throw e
        }
    }, [accounts, inProgress, instance])

    const getSaraAccessToken = useCallback(async () => {
        const account = instance.getActiveAccount() ?? accounts[0]
        if (!account) throw new Error('No signed-in account found.')

        try {
            const resp = await instance.acquireTokenSilent({ ...saraLoginRequest, account })
            return resp.accessToken
        } catch (e: any) {
            // 1) If MSAL is already doing an interactive flow, do NOT start another
            if (e?.errorCode === 'interaction_in_progress' || inProgress !== 'none') {
                throw e
            }

            // 2) If an interactive login/consent is required, trigger redirect once
            const interactionRequired =
                e instanceof InteractionRequiredAuthError ||
                e?.errorCode === 'interaction_required' ||
                e?.errorCode === 'consent_required' ||
                e?.errorCode === 'login_required'

            if (interactionRequired) {
                await instance.acquireTokenRedirect({ ...saraLoginRequest, account })
                // Redirect navigates away; this is mostly to satisfy TS control flow
                throw e
            }

            // 3) Otherwise bubble up
            throw e
        }
    }, [accounts, inProgress, instance])

    useEffect(() => {
        if (accounts.length > 0 || instance.getActiveAccount()) return

        if (inProgress !== InteractionStatus.None) return

        instance.loginRedirect(backendLoginRequest)
    }, [accounts.length, inProgress, instance])

    const value = useMemo(
        () => ({ getBackendAccessToken, getSaraAccessToken, isAuthenticated }),
        [getBackendAccessToken, getSaraAccessToken, isAuthenticated]
    )

    return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}
