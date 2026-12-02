import { useContext } from 'react'
import { AuthContext } from 'contexts/AuthContext'
import { FlotillaSite } from 'pages/FlotillaSite'
import { LanguageProvider } from 'contexts/LanguageContext'
import { AuthProvider } from 'contexts/AuthProvider'
import { MediaStreamProvider } from 'contexts/MediaStreamContext'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { GlobalStyle } from 'components/Styles/GlobalStyle'
import { readDeviceMode } from 'contexts/DeviceSession'

export const queryClient = new QueryClient()
const clearSession = () => queryClient.clear()

const AuthenticatedSite = () => {
    const { isAuthenticated } = useContext(AuthContext)
    return isAuthenticated ? (
        <MediaStreamProvider>
            <FlotillaSite />
        </MediaStreamProvider>
    ) : null
}

const App = ({ initialDeviceMode }: { initialDeviceMode?: ReturnType<typeof readDeviceMode> }) => (
    <LanguageProvider>
        <QueryClientProvider client={queryClient}>
            <GlobalStyle />
            <AuthProvider onSessionCleared={clearSession} initialDeviceMode={initialDeviceMode}>
                <AuthenticatedSite />
            </AuthProvider>
        </QueryClientProvider>
    </LanguageProvider>
)

export default App
