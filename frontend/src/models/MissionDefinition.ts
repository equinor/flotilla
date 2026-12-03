import { InspectionArea } from './InspectionArea'
import { Mission } from './Mission'
import { AutoScheduleFrequency } from './AutoScheduleFrequency'
import { Pose } from './Pose'
import { Position } from './Position'
import { AcousticInspectionMetadata, SensorType } from './Task'

export enum AnalysisType {
    Fencilla = 'Fencilla',
    CLOE = 'CLOE',
    ThermalReading = 'ThermalReading',
    CO2 = 'CO2',
    AcousticMeasurement = 'AcousticMeasurement',
}

interface ZoomDescription {
    objectWidth: number
    objectHeight: number
}

export interface MissionTaskDefinition {
    tagId: string
    description?: string
    robotPose: Pose
    targetPosition: Position
    zoomDescription?: ZoomDescription
    analysisTypes: AnalysisType[]
    sensorType: SensorType
    videoDuration?: number
    acousticInspectionMetadata?: AcousticInspectionMetadata
}

export interface MissionDefinition {
    id: string
    name: string
    isAdHoc: boolean
    robotMissionId?: string | null
    installationCode: string
    comment?: string
    autoScheduleFrequency?: AutoScheduleFrequency
    lastSuccessfulRun?: Mission
    inspectionArea: InspectionArea
    tasks: MissionTaskDefinition[]
}
