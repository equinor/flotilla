import { Typography } from '@equinor/eds-core-react'
import { ReactNode, useMemo } from 'react'
import { MissionDefinitionTaskTable, TaskAndData, TaskTable } from './TaskOverview/TaskTable'
import { useLanguageContext } from 'contexts/LanguageContext'
import { MissionDefinitionPlantMap, PlantMap } from './MapPosition/PointillaMapView'
import { TableAndMapLayout } from 'components/Layouts/TableAndMapLayout'
import { MissionDefinition } from 'models/MissionDefinition'
import { RobotWithoutTelemetry } from 'models/Robot'
import type { RecordedMapPose } from './VideoStream/recordingPose'

interface TaskTableAndMapProps {
    tasksAndData: TaskAndData[]
    plantCode: string
    robot: RobotWithoutTelemetry
    showLiveRobotPosition: boolean
    recordedPose?: RecordedMapPose
    children?: ReactNode
}

interface MissionDefinitionTaskTableAndMapProps {
    missionDefinition: MissionDefinition
}

export const TaskTableAndMap = ({
    tasksAndData,
    plantCode,
    robot,
    showLiveRobotPosition,
    recordedPose,
    children,
}: TaskTableAndMapProps) => {
    const { TranslateText } = useLanguageContext()
    const tasks = useMemo(() => tasksAndData.map(({ task }) => task), [tasksAndData])

    return (
        <TableAndMapLayout
            title={<Typography variant="h4">{TranslateText('Tasks')}</Typography>}
            table={<TaskTable tasksAndData={tasksAndData} />}
            map={
                plantCode && (
                    <PlantMap
                        plantCode={plantCode}
                        floorId="0"
                        tasks={tasks}
                        robot={robot}
                        showLiveRobotPosition={showLiveRobotPosition}
                        recordedPose={recordedPose}
                    />
                )
            }
        >
            {children}
        </TableAndMapLayout>
    )
}

export const MissionDefinitionTaskTableAndMap = ({ missionDefinition }: MissionDefinitionTaskTableAndMapProps) => {
    const { TranslateText } = useLanguageContext()
    const plantCode = missionDefinition.inspectionArea.plantCode
    return (
        <TableAndMapLayout
            title={<Typography variant="h4">{TranslateText('Tasks')}</Typography>}
            table={<MissionDefinitionTaskTable tasks={missionDefinition.tasks} />}
            map={
                plantCode && (
                    <MissionDefinitionPlantMap plantCode={plantCode} floorId="0" tasks={missionDefinition.tasks} />
                )
            }
        />
    )
}
