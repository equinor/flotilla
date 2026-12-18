import { createContext, FC, useContext, useEffect, useMemo, useState } from 'react'
import { Mission, MissionStatus } from 'models/Mission'
import { SignalREventLabels, useSignalRContext } from './SignalRContext'
import { unsubscribeAll } from 'utils/signalR'
import { TaskStatus } from 'models/Task'
import { useLanguageContext } from './LanguageContext'
import { useAlertContext } from './AlertContext'
import { useBackendApi } from 'api/UseBackendApi'
import { AuthContext } from './AuthContext'
import { InstallationContext } from './InstallationContext'
import { useOnPageVisible } from 'hooks/usePageVisibility'

interface IMissionRunsContext {
    ongoingMissions: Mission[]
}

interface Props {
    children: React.ReactNode
}

const defaultMissionRunsContext: IMissionRunsContext = {
    ongoingMissions: [],
}

const MissionRunsContext = createContext<IMissionRunsContext>(defaultMissionRunsContext)

const anyRemainingTasks = (mission: Mission) =>
    !mission.tasks.every((t) => t.status !== TaskStatus.InProgress && t.status !== TaskStatus.NotStarted)

const updateOngoingMissionsWithUpdatedMission = (oldMissionList: Mission[], updatedMission: Mission) => {
    const existingMissionIndex = oldMissionList.findIndex((m) => m.id === updatedMission.id)
    if ([MissionStatus.Ongoing, MissionStatus.Pending, MissionStatus.Paused].includes(updatedMission.status)) {
        if (existingMissionIndex !== -1) {
            // Mission is ongoing and in the queue
            oldMissionList[existingMissionIndex] = updatedMission
        } else {
            // Mission is ongoing and not in the queue
            if (anyRemainingTasks(updatedMission))
                // Do not add missions with no remaining tasks
                return [...oldMissionList, updatedMission]
        }
    } else {
        if (existingMissionIndex !== -1) {
            // Mission is not ongoing and in the queue
            oldMissionList.splice(existingMissionIndex, 1)
        }
    }
    return oldMissionList
}

const useMissionRuns = (): IMissionRunsContext => {
    const [ongoingMissions, setOngoingMissions] = useState<Mission[]>([])
    const { registerEvent, connectionReady } = useSignalRContext()
    const { TranslateText } = useLanguageContext()
    const { setBanner } = useAlertContext()
    const { installation } = useContext(InstallationContext)
    const { isAuthenticated } = useContext(AuthContext)
    const backendApi = useBackendApi()

    const fetchMissionRuns = async (params: {
        installationCode: string
        statuses: MissionStatus[]
        pageSize: number
        orderBy: string
    }): Promise<Mission[]> => {
        const response = await backendApi.getMissionRuns(params)
        return response.content
    }

    useEffect(() => {
        if (!connectionReady) return
        return unsubscribeAll([
            registerEvent(SignalREventLabels.missionRunUpdated, (username: string, message: string) => {
                const updatedMission: Mission = JSON.parse(message)

                setOngoingMissions((oldMissionList) => {
                    const oldMissionListCopy = [...oldMissionList]
                    return updateOngoingMissionsWithUpdatedMission(oldMissionListCopy, updatedMission)
                })
            }),
            registerEvent(SignalREventLabels.missionRunDeleted, (username: string, message: string) => {
                const deletedMission: Mission = JSON.parse(message)
                setOngoingMissions((missions) => {
                    const oldMissionListCopy = [...missions]
                    const ongoingIndex = oldMissionListCopy.findIndex((m) => m.id === deletedMission.id)
                    if (ongoingIndex !== -1) oldMissionListCopy.splice(ongoingIndex, 1) // Remove deleted mission
                    return oldMissionListCopy
                })
            }),
        ])
    }, [registerEvent, connectionReady])

    const fetchAndUpdateMissions = () => {
        const onFetchError = () => {
            const errorMessage = TranslateText('Failed to retrieve mission runs')
            setBanner(errorMessage, 'error')
        }

        fetchMissionRuns({
            installationCode: installation.installationCode,
            statuses: [MissionStatus.Ongoing, MissionStatus.Pending, MissionStatus.Paused],
            pageSize: 100,
            orderBy: 'StartTime desc',
        })
            .then((ongoing) => setOngoingMissions(ongoing ?? []))
            .catch(() => {
                onFetchError()
                setOngoingMissions([])
            })
    }

    useEffect(() => {
        if (!isAuthenticated) return
        fetchAndUpdateMissions()
        // isAuthenticated must be listed: when the provider mounts before MSAL has an
        // active account the guard returns early, and without it the missions are never
        // fetched once authentication completes.
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [installation, isAuthenticated])

    useOnPageVisible(() => {
        if (isAuthenticated) fetchAndUpdateMissions()
    })

    const filteredOngoingMissions = useMemo(
        () => ongoingMissions.filter((m) => m.installationCode === installation.installationCode),
        [ongoingMissions, installation.installationCode]
    )

    return {
        ongoingMissions: filteredOngoingMissions,
    }
}

export const MissionRunsProvider: FC<Props> = ({ children }) => {
    const { ongoingMissions } = useMissionRuns()
    return <MissionRunsContext.Provider value={{ ongoingMissions }}>{children}</MissionRunsContext.Provider>
}

export const useMissionsContext = () => useContext(MissionRunsContext)
