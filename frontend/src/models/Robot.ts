import { BatteryStatus } from './Battery'
import { DocumentInfo } from './DocumentInfo'
import { Installation, placeholderInstallation } from './Installation'
import { Pose } from './Pose'

export enum RobotType {
    TaurobInspector = 'TaurobInspector',
    TaurobOperator = 'TaurobOperator',
    Robot = 'Robot',
    Turtlebot = 'Turtlebot',
    AnymalX = 'AnymalX',
    AnymalD = 'AnymalD',
    NoneType = 'NoneType',
}

export enum AtexClassification {
    Atex = 'ATEX',
    NonAtex = 'Non-ATEX',
    Unknown = 'Unknown',
}

export const robotAtexClassification: Readonly<Record<RobotType, AtexClassification>> = {
    [RobotType.TaurobInspector]: AtexClassification.Atex,
    [RobotType.TaurobOperator]: AtexClassification.Atex,
    [RobotType.Robot]: AtexClassification.NonAtex,
    [RobotType.Turtlebot]: AtexClassification.Unknown,
    [RobotType.AnymalX]: AtexClassification.Unknown,
    [RobotType.AnymalD]: AtexClassification.NonAtex,
    [RobotType.NoneType]: AtexClassification.Unknown,
}

export const shouldDisplayRobotPressure = (type: RobotType): boolean =>
    type !== RobotType.AnymalD && type !== RobotType.AnymalX

export enum RobotStatus {
    Available = 'Available',
    Busy = 'Busy',
    Offline = 'Offline',
    BlockedProtectiveStop = 'BlockedProtectiveStop',
    Home = 'Home',
    Recharging = 'Recharging',
    RechargingWithMission = 'RechargingWithMission',
    ReturningHome = 'ReturningHome',
    ReturnHomePaused = 'ReturnHomePaused',
    Paused = 'Paused',
    ConnectionIssues = 'Connection Issues',
    UnknownStatus = 'UnknownStatus',
    InterventionNeeded = 'InterventionNeeded',
    Lockdown = 'Lockdown',
    GoingToLockdown = 'GoingToLockdown',
    GoingToRecharging = 'GoingToRecharging',
    GoingToRechargingWithMission = 'GoingToRechargingWithMission',
    Maintenance = 'Maintenance',
    Pausing = 'Pausing',
    PausingReturnHome = 'PausingReturnHome',
    Stopping = 'Stopping',
    StoppingReturnHome = 'StoppingReturnHome',
}

export interface RobotWithoutTelemetry {
    id: string
    name?: string
    serialNumber?: string
    currentInstallation: Installation
    status: RobotStatus
    robotCapabilities?: RobotCapabilitiesEnum[]
    deprecated: boolean
    host?: string
    logs?: string
    port?: number
    documentation?: DocumentInfo[]
    isarUri?: string
    currentInspectionAreaId?: string
    type: RobotType
    averageDurationPerTag?: number
}
interface RobotTelemetry {
    batteryLevel: number
    batteryState: BatteryStatus
    pressureLevel: number
    pose: Pose
}
export const robotTelemetryPropsList = ['batteryLevel', 'batteryState', 'pressureLevel', 'pose']
export const placeholderRobot: RobotWithoutTelemetry = {
    id: 'placeholderRobotId',
    currentInstallation: placeholderInstallation,
    status: RobotStatus.Available,
    deprecated: false,
    type: RobotType.Robot,
}

enum RobotCapabilitiesEnum {
    stored_mission = 'stored_mission',
    take_thermal_image = 'take_thermal_image',
    take_image = 'take_image',
    take_video = 'take_video',
    take_thermal_video = 'take_thermal_video',
    take_gas_measurement = 'take_gas_measurement',
    record_audio = 'record_audio',
    auto_return_to_home = 'auto_return_to_home',
    return_to_home = 'return_to_home',
}

export const getRobotTypeString = (type: RobotType): string => {
    if (type === RobotType.TaurobInspector || type === RobotType.TaurobOperator) return 'Taurob'
    return type.toString()
}

export interface RobotPropertyUpdate {
    robotId: string
    propertyName: keyof RobotWithoutTelemetry
    propertyValue: any
}
export interface RobotTelemetryPropertyUpdate {
    robotId: string
    telemetryName: keyof RobotTelemetry
    telemetryValue: number | BatteryStatus | Pose
}
