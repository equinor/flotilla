import { config } from 'config'
import { BrowserRouter, Navigate, Route, Routes, Outlet, useParams } from 'react-router'
import { AssetSelectionPage } from './AssetSelectionPage'
import { InfoPage } from './InfoPage'
import { MissionDefinitionPageRouter, MissionPageRouter, RobotPageRouter, SimpleMissionPageRouter } from './PageRouter'
import { PageNotFound } from './NotFoundPage'
import { FencillaViewPageRouter } from './DataViewPage/FencillaViewPage'
import { MissionControlPage } from './MissionControlPage'
import { MissionSchedulingPage } from './MissionSchedulingPage'
import { MissionHistoryPage } from './MissionHistoryPage'
import { AutoSchedulePage } from './AutoSchedulePage'
import { CircularProgress } from '@equinor/eds-core-react'
import { Typography } from '@equinor/eds-core-react'
import { InstallationContext, useInstallationOrUndefined } from 'contexts/InstallationContext'
import { AssetProvider } from 'contexts/AssetContext'
import { AlertProvider } from 'contexts/AlertContext'
import { SignalRProvider } from 'contexts/SignalRContext'
import { InspectionsProvider } from 'contexts/InspectionsContext'
import { MissionDefinitionsProvider } from 'contexts/MissionDefinitionsContext'
import { MissionRunsProvider } from 'contexts/MissionRunsContext'
import { MissionControlProvider } from 'contexts/MissionControlContext'
import { MediaStreamProvider } from 'contexts/MediaStreamContext'
import styled from 'styled-components'
import { useLanguageContext } from 'contexts/LanguageContext'
import { CloeDataViewPage } from './DataViewPage/CloeDataViewPage'
import { DataOverviewPage } from './DataOverviewPage'
import { ThermalReadingViewPage } from './DataViewPage/ThermalReadingViewPage'
import { DashboardPage } from './DashboardPage/DashboardPage'
import { OldFencillaViewPage } from './DataViewPage/OldFencillaViewPage'

const StyledLoading = styled.div`
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 1rem;
    padding: 2rem;
`

export const FlotillaSite = () => {
    return (
        <>
            <BrowserRouter basename={config.FRONTEND_BASE_ROUTE}>
                <Routes>
                    <Route path="/" element={<AssetSelectionPage />} />
                    <Route path=":installationCode" element={<InstallationLayout />}>
                        <Route path="dashboard" element={<DashboardPage />} />
                        <Route index element={<Navigate to="mission-control" replace />} />
                        <Route path="mission-control" element={<MissionControlPage />} />
                        <Route path="mission-scheduling" element={<MissionSchedulingPage />} />
                        <Route path="history" element={<MissionHistoryPage />} />
                        <Route path="auto-schedule" element={<AutoSchedulePage />} />
                        <Route path="data-overview" element={<DataOverviewPage />} />
                        {/* data-view needs to redirect to fencilla-view for backwards compatibility */}
                        <Route path="data-view" element={<OldFencillaViewPage />} />
                        <Route path="fencilla-view" element={<FencillaViewPageRouter />} />
                        <Route path="cloe-view" element={<CloeDataViewPage />} />
                        <Route path="thermal-reading-view" element={<ThermalReadingViewPage />} />
                        <Route path="mission/:missionId" element={<MissionPageRouter />} />
                        <Route path="mission-simple" element={<SimpleMissionPageRouter />} />
                        <Route path="missiondefinition/:missionId" element={<MissionDefinitionPageRouter />} />
                        <Route path="robot/:robotId" element={<RobotPageRouter />} />
                    </Route>
                    <Route path="/info" element={<InfoPage />} />
                    <Route path="/not-found" element={<PageNotFound />} />
                    <Route path="*" element={<PageNotFound />} />
                </Routes>
            </BrowserRouter>
        </>
    )
}

const InstallationLayout = () => {
    const { installationCode } = useParams()
    const { TranslateText } = useLanguageContext()
    const installation = useInstallationOrUndefined(installationCode!)

    if (!installation || installation.installationCode.toLowerCase() !== installationCode!.toLowerCase()) {
        return (
            <StyledLoading>
                <CircularProgress />
                <Typography variant="h2">{TranslateText('Loading installation data') + '...'}</Typography>
            </StyledLoading>
        )
    }

    return (
        <>
            <InstallationContext.Provider
                value={{
                    installation,
                }}
            >
                <SignalRProvider>
                    {/* SignalRProvider Needs to be within an installation in order to reset connections when changing installation */}
                    <AssetProvider>
                        {/* AssetProvider Requires knowing the installation and SignalR */}
                        <AlertProvider>
                            {/* AlertProvider Requires knowing the installation, signalR and assetContext */}
                            <InspectionsProvider>
                                {/* InspectionsProvider Requires SignalR, */}
                                <MissionDefinitionsProvider>
                                    {/* MissionDefinitionsProvider Requires SignalR, Alert and Installation */}
                                    <MissionRunsProvider>
                                        {/* MissionRunsProvider Requires SignalR, Alert and Installation */}
                                        <MissionControlProvider>
                                            {/* MissionControlProvider Requires Alert and AssetContext */}
                                            <MediaStreamProvider>
                                                <Outlet />
                                            </MediaStreamProvider>
                                        </MissionControlProvider>
                                    </MissionRunsProvider>
                                </MissionDefinitionsProvider>
                            </InspectionsProvider>
                        </AlertProvider>
                    </AssetProvider>
                </SignalRProvider>
            </InstallationContext.Provider>
        </>
    )
}
