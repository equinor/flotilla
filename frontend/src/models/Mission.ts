import { InspectionArea } from './InspectionArea'
import { RobotWithoutTelemetry } from './Robot'
import { Task } from './Task'

export enum MissionStatus {
    Pending = 'Pending',
    Ongoing = 'Ongoing',
    Paused = 'Paused',
    Aborted = 'Aborted',
    Cancelled = 'Cancelled',
    Failed = 'Failed',
    Successful = 'Successful',
    PartiallySuccessful = 'PartiallySuccessful',
    Queued = 'Queued',
    PausedToCharge = 'PausedToCharge',
}

export const missionStatusFilterOptionsIterable = [
    MissionStatus.Successful,
    MissionStatus.PartiallySuccessful,
    MissionStatus.Aborted,
    MissionStatus.Failed,
    MissionStatus.Cancelled,
] as const
export type MissionStatusFilterOptions = (typeof missionStatusFilterOptionsIterable)[number]

export interface Mission {
    id: string
    missionId: string
    robotMissionId?: string | null
    name: string
    description?: string
    statusReason?: string
    comment?: string
    installationCode: string
    inspectionArea: InspectionArea
    robot: RobotWithoutTelemetry
    status: MissionStatus
    isCompleted: boolean
    creationTime: Date
    startTime?: Date
    endTime?: Date
    estimatedTaskDuration?: number
    tasks: Task[]
}
