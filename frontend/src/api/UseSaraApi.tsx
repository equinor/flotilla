import { useContext, useMemo } from 'react'
import { AuthContext } from 'contexts/AuthContext'
import { BackendAPICaller } from './ApiCaller'
import { config } from 'config'
import { SaraApi } from './SaraApi'

export function useSaraApi() {
    const { getSaraAccessToken, getBackendAccessToken, isDevice, onDeviceResponse } = useContext(AuthContext)

    return useMemo(() => {
        const api = new BackendAPICaller(
            isDevice ? getBackendAccessToken : getSaraAccessToken,
            isDevice ? `${config.BACKEND_URL}/dashboard/sara` : config.SARA_URL,
            {
                device: isDevice,
                // Detail records can be absent while analysis is pending. Query
                // observers handle 404s; they should not disable the whole dashboard.
                onResponse: isDevice
                    ? (status) => {
                          if (status !== 404) onDeviceResponse?.(status)
                      }
                    : undefined,
            }
        )
        return new SaraApi(api)
    }, [getSaraAccessToken, getBackendAccessToken, isDevice, onDeviceResponse])
}
