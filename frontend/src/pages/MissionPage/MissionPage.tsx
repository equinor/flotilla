import { VideoStreamWindow } from 'pages/MissionPage/VideoStream/VideoStreamWindow'
import { Mission } from 'models/Mission'
import { useContext, useEffect, useMemo, useState } from 'react'
import styled from 'styled-components'
import { MissionHeader, SimpleMissionHeader } from './MissionHeader/MissionHeader'
import { Header } from 'components/Header/Header'
import { SignalREventLabels, useSignalRContext } from 'contexts/SignalRContext'
import { useAlertContext } from 'contexts/AlertContext'
import { useLanguageContext } from 'contexts/LanguageContext'
import { PageContent, PageBackground, VideoStreamSection } from 'components/Styles/StyledComponents'
import { TaskTableAndMap } from './TaskTableAndMap'
import { useNavigate, useSearchParams } from 'react-router'
import { useBackendApi } from 'api/UseBackendApi'
import { InstallationContext } from 'contexts/InstallationContext'
import { useInspectionsContext } from 'contexts/InspectionsContext'
import { MissionResults } from './MissionResults/MissionResults'
import { groupInspectionsByTask } from 'models/InspectionRecord'
import { MissionRecordings } from './VideoStream/MissionRecordings'
import { MissionViewSelector } from './MissionViewSelector'
import type { MissionView } from './MissionViewSelector'
import { useRecordingPose } from './VideoStream/useRecordingPose'

const MissionVideoStreamSection = styled(VideoStreamSection)`
    grid-template-columns: minmax(0, 1fr);
    overflow-x: auto;
    &:empty {
        display: none;
    }
`

const useMissionSelector = (missionId: string | undefined, lookupInspectionId: string | undefined) => {
    // eslint-disable-next-line @typescript-eslint/no-unused-vars
    const [searchParams, setSearchParams] = useSearchParams()
    const navigate = useNavigate()
    const { TranslateText } = useLanguageContext()
    const { setBanner } = useAlertContext()
    const [selectedMission, setSelectedMission] = useState<Mission>()
    const { registerEvent, connectionReady } = useSignalRContext()
    const backendApi = useBackendApi()

    useEffect(() => {
        if (!connectionReady) return
        return registerEvent(SignalREventLabels.missionRunUpdated, (username: string, message: string) => {
            const updatedMission: Mission = JSON.parse(message)
            setSelectedMission((oldMission) => (updatedMission.id === oldMission?.id ? updatedMission : oldMission))
        })
    }, [registerEvent, connectionReady])

    useEffect(() => {
        if (!lookupInspectionId) return
        backendApi
            .getMissionRunByTaskId(lookupInspectionId)
            .then((mission) => {
                setSearchParams(
                    (prev) => {
                        prev.set('id', mission.id)
                        return prev
                    },
                    { replace: true }
                )
                setSelectedMission(mission)
            })
            .catch(() => {
                navigate(`/not-found`)
            })
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [lookupInspectionId, backendApi])

    useEffect(() => {
        if (lookupInspectionId) return

        if (!missionId) {
            navigate(`/not-found`)
            return
        }
        if (selectedMission?.id === missionId) return

        backendApi
            .getMissionRunById(missionId)
            .then((mission) => {
                setSelectedMission(mission)
            })
            .catch(() => {
                const errorMessage = TranslateText('Failed to find mission with ID {0}', [missionId])
                setBanner(errorMessage, 'error')
            })
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [missionId, lookupInspectionId, backendApi])

    return { selectedMission }
}

const MissionPageWithMission = ({ mission, includeHeader = true }: { mission: Mission; includeHeader: boolean }) => {
    const canViewHistory = mission.isCompleted || Boolean(mission.endTime)
    const [selectedView, setSelectedView] = useState<MissionView>(canViewHistory ? 'historic' : 'live')
    const activeView = canViewHistory ? selectedView : 'live'
    const [recordingTimestamp, setRecordingTimestamp] = useState<number>()
    const recordedPose = useRecordingPose(
        mission.installationCode,
        mission.id,
        activeView === 'historic' ? recordingTimestamp : undefined
    )
    const { installation } = useContext(InstallationContext)
    const { useSaraListData } = useInspectionsContext()
    const { data, isPending, isError } = useSaraListData(
        mission.tasks.map((t) => t.id),
        null,
        null,
        null,
        null,
        null
    )

    const taskDataInSelectedMission = useMemo(() => {
        const resultsByTask = new Map(
            groupInspectionsByTask(data ?? []).map((result) => [result.inspection.inspectionId, result])
        )
        return mission.tasks.map((task) => {
            const result = resultsByTask.get(task.id)
            return { task, data: result?.inspection, measurements: result?.measurements ?? [] }
        })
    }, [data, mission.tasks])

    const selectMissionView = (view: MissionView) => {
        if (view === activeView) return
        setRecordingTimestamp(undefined)
        setSelectedView(view)
    }

    return (
        <>
            {includeHeader ? <Header installation={installation} /> : <></>}
            <PageBackground>
                <PageContent>
                    {includeHeader ? <MissionHeader mission={mission} /> : <SimpleMissionHeader mission={mission} />}
                    <MissionViewSelector
                        activeView={activeView}
                        canViewHistory={canViewHistory}
                        onSelectView={selectMissionView}
                    />
                    <TaskTableAndMap
                        tasksAndData={taskDataInSelectedMission}
                        plantCode={mission.inspectionArea.plantCode}
                        robot={mission.robot}
                        showLiveRobotPosition={activeView === 'live'}
                        recordedPose={recordedPose}
                    >
                        <MissionVideoStreamSection>
                            {activeView === 'historic' ? (
                                <MissionRecordings
                                    mission={mission}
                                    onPlaybackTimestampChange={setRecordingTimestamp}
                                />
                            ) : (
                                <VideoStreamWindow robotId={mission.robot.id} />
                            )}
                        </MissionVideoStreamSection>
                        <MissionResults
                            data={data ?? []}
                            tasks={mission.tasks}
                            isPending={isPending}
                            isError={isError}
                            installationName={installation.name}
                        />
                    </TaskTableAndMap>
                </PageContent>
            </PageBackground>
        </>
    )
}

export const MissionPage = ({
    missionId,
    lookupInspectionId,
    includeHeader = true,
}: {
    missionId: string | undefined
    /** Set by the mission-simple route only; see useMissionSelector. */
    lookupInspectionId: string | undefined
    includeHeader: boolean
}) => {
    const { selectedMission } = useMissionSelector(missionId, lookupInspectionId)
    const { installation } = useContext(InstallationContext)

    return selectedMission ? (
        <MissionPageWithMission key={selectedMission.id} mission={selectedMission} includeHeader={includeHeader} />
    ) : (
        <>
            {includeHeader ? <Header installation={installation} /> : <></>}
            <PageBackground />
        </>
    )
}
