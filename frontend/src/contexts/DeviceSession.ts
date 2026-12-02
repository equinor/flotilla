import { config } from 'config'

export const deviceStorageKey = 'flotilla-dashboard-credential'
export const deviceSetupPath = `${config.FRONTEND_BASE_ROUTE.replace(/\/$/, '')}/device`

export const readDeviceMode = () => {
    try {
        const credential = window.localStorage.getItem(deviceStorageKey)
        return {
            enabled: !!credential || window.location.pathname.replace(/\/$/, '') === deviceSetupPath,
            credential,
            error: '',
        }
    } catch {
        return { enabled: true, credential: null, error: 'Browser storage is unavailable. Enable storage and retry.' }
    }
}
