import { AnalysisType } from './MissionDefinition'
import { Pose } from './Pose'
import { Position } from './Position'
import { Task } from './Task'

interface AnalysisResult {
    analysisId: string
    analysisType: string
    value?: string | null
    unit?: string | null
    confidence?: number | null
    warning?: string | null
}

export interface Feedback {
    id: string
    analysisRunId: string
    isCorrect: boolean
}

interface AnalysisRun {
    id: string
    runNumber: number
    status: string
    feedback?: Feedback | null
}

interface InspectionResult {
    id: string
    inspectionRecordId: string
    workflowId?: string | null
    source: 'Isar' | 'Argo'
    analysisType: string
    createdAt: string
    detection?: boolean | null
    value?: number | null
    unit?: string | null
    decimalPlaces?: number | null
    confidence?: number | null
    warning?: string | null
}

interface Analysis {
    id: string
    name: string
    analysisType: string
    createdAt: string
    anonymizedSAS?: string
    visualizedSAS?: string
    result?: AnalysisResult
    runs?: AnalysisRun[]
}

export enum FileType {
    VIDEO = 'Video',
    IMAGE = 'Image',
    SOUND = 'Sound',
    VALUE = 'Value',
}

export interface InspectionRecord {
    id: string
    inspectionId: string
    installationCode: string
    createdAt: Date
    inspectionType: string
    blobStorageLocation?: { blobName: string } | null
    tag: string
    targetPosition: Position
    robotPose: Pose
    analyses?: Analysis[]
    results?: InspectionResult[]
    inspectionDescription: string
    robotName: string
    timestamp: number
    analysisGroupId: string
    flotillaMissionId?: string | null
}

// Mirrors the backend InspectionResultMessage sent with the
// "Inspection Visulization Ready" SignalR event.
export interface FlotillaInspectionResultMessage {
    inspectionId: string
}

export interface FlotillaAnalysisResultMessage {
    inspectionId: string
    analysisType: AnalysisType
    installationCode: string
}

export interface InspectionData {
    inspectionId: string
    inspectionType: string
    missionId?: string
    analysisId?: string
    measurementRecordId?: string
    analysisRunId?: string
    feedback?: Feedback
    visualizedSAS?: string
    fileType: FileType
    anonymizedSAS?: string
    analysisType?: string
    tag: string
    createdAt: Date
    targetPosition: Position
    robotPose: Pose
    inspectionDescription: string
    value?: string
    unit?: string
    confidence?: number
    warning?: string
}

export const hasInspectionAnalysis = (inspection: InspectionData | undefined): boolean =>
    Boolean(
        inspection &&
        ((inspection.visualizedSAS && inspection.visualizedSAS !== inspection.anonymizedSAS) ||
            inspection?.value ||
            Boolean(inspection?.warning))
    )

export interface TaskMeasurement {
    recordId: string
    inspectionType: string
}

interface TaskResult {
    inspection: InspectionData
    measurements: TaskMeasurement[]
}

const getTaskMeasurements = (inspections: InspectionData[]): TaskMeasurement[] =>
    inspections
        .flatMap((inspection) =>
            inspection.measurementRecordId
                ? [{ recordId: inspection.measurementRecordId, inspectionType: inspection.inspectionType }]
                : []
        )
        .sort((left, right) => left.inspectionType.localeCompare(right.inspectionType))

export const groupInspectionsByTask = (inspections: InspectionData[]): TaskResult[] =>
    [...Map.groupBy(inspections, (inspection) => inspection.inspectionId).values()].map((taskInspections) => ({
        inspection: taskInspections[0],
        measurements: getTaskMeasurements(taskInspections),
    }))

export const sortByTaskOrder = (inspections: InspectionData[], tasks: Task[]): InspectionData[] =>
    tasks.flatMap((task) => inspections.filter((inspection) => inspection.inspectionId === task.id))

export const sortFindingsFirst = (inspections: InspectionData[]): InspectionData[] => {
    const findingTaskIds = new Set(
        inspections.filter((inspection) => inspection.warning).map((inspection) => inspection.inspectionId)
    )
    return inspections.toSorted(
        (left, right) => Number(findingTaskIds.has(right.inspectionId)) - Number(findingTaskIds.has(left.inspectionId))
    )
}

const imageFileEndings = ['jpg', 'jpeg', 'png', 'gif']

const videoFileEndings = ['mp4', 'mpg', 'mpeg', 'm4v']

const inspectionOnlyAnalysisTypes = ['Anonymize', 'AnonymizeVideo', 'AnonymizeAcoustic', 'Passthrough']

// Inspection values are read through the measurement endpoint, not shown as analysis results.
const latestInspectionResult = (record: InspectionRecord): InspectionResult | undefined =>
    record.results
        ?.filter((result) => result.analysisType !== 'InspectionValue')
        .toSorted((left, right) => right.createdAt.localeCompare(left.createdAt))[0]

const inspectionResultToFields = (result: InspectionResult) => ({
    analysisType: result.analysisType,
    value:
        result.detection != null
            ? String(result.detection)
            : result.value != null
              ? result.value.toFixed(result.decimalPlaces ?? 2)
              : undefined,
    unit: result.detection != null ? undefined : (result.unit ?? undefined),
    confidence: result.confidence != null ? result.confidence * 100 : undefined,
    warning: result.warning ?? (result.detection === true ? detectionWarning(result.analysisType) : undefined),
})

const detectionWarning = (analysisType: string): string =>
    analysisType === AnalysisType.AcousticMeasurement ? 'Leak detected' : 'Finding'

const sasURLToFileType = (sasURL: string): FileType => {
    const pathname = new URL(sasURL).pathname
    const filename = pathname.split('/').pop()
    const fileEnding = filename!.split('.').pop()!.toLowerCase()

    if (imageFileEndings.includes(fileEnding.toLowerCase())) return FileType.IMAGE
    if (videoFileEndings.includes(fileEnding.toLowerCase())) return FileType.VIDEO
    throw new Error(`Unsupported file type for SAS URL: ${sasURL}`)
}

export const inspectionRecordToInspectionData = (record: InspectionRecord): InspectionData | null => {
    const measurementRecordId = record.blobStorageLocation?.blobName.toLowerCase().endsWith('.json')
        ? record.id
        : undefined
    const analysis = record.analyses?.[record.analyses.length - 1]
    if (!analysis && !measurementRecordId) return null

    const sas = analysis?.anonymizedSAS ?? analysis?.visualizedSAS
    const fileType = sas ? sasURLToFileType(sas) : FileType.VALUE
    const isInspectionOnly = inspectionOnlyAnalysisTypes.includes(analysis?.analysisType ?? '')
    const persisted = latestInspectionResult(record)
    const result = persisted ? inspectionResultToFields(persisted) : isInspectionOnly ? undefined : analysis?.result

    // Feedback is given per analysis run, so mirror the choice of analysis above
    // and use the latest run.
    const latestRun = isInspectionOnly ? undefined : analysis?.runs?.[analysis.runs.length - 1]

    return {
        inspectionId: record.inspectionId,
        inspectionType: record.inspectionType,
        missionId: record.flotillaMissionId ?? undefined,
        analysisId: analysis?.id,
        measurementRecordId: measurementRecordId,
        analysisRunId: latestRun?.id,
        feedback: latestRun?.feedback ?? undefined,
        visualizedSAS: isInspectionOnly ? undefined : analysis?.visualizedSAS,
        anonymizedSAS: isInspectionOnly ? sas : analysis?.anonymizedSAS,
        analysisType: persisted?.analysisType ?? analysis?.analysisType,
        tag: record.tag,
        createdAt: record.createdAt,
        targetPosition: record.targetPosition,
        robotPose: record.robotPose,
        fileType: fileType,
        inspectionDescription: record.inspectionDescription,
        value: result?.value ?? undefined,
        unit: result?.unit ?? undefined,
        confidence: result?.confidence ?? undefined,
        warning: result?.warning ?? undefined,
    }
}
