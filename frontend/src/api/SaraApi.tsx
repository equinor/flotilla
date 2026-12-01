import { Feedback, InspectionData, InspectionRecord, inspectionRecordToInspectionData } from 'models/InspectionRecord'
import { BackendAPICaller } from './ApiCaller'
import { handleError } from './ApiError'
import { AnalysisType } from 'models/MissionDefinition'
import type { MissionRecording, MissionRecordingAccess, MissionRecordingMetadata } from 'models/MissionRecording'

interface PaginatedInspectionRecords {
    items: InspectionRecord[]
    pageNumber: number
    pageSize: number
    totalCount: number
    totalPages: number
    hasNext: boolean
    hasPrevious: boolean
}

const inspectionRecordPageSize = 200

interface InspectionMeasurement {
    value: number
    unit: string
    decimalPlaces?: number | null
}

export class SaraApi {
    constructor(private readonly api: BackendAPICaller) {}

    async getSaraDataByInspectionId(inspectionId: string): Promise<InspectionData> {
        const path: string = 'api/inspection-record/inspection-id/' + inspectionId

        const content = this.api
            .GET<InspectionRecord>(path)
            .then((response) => {
                const data = inspectionRecordToInspectionData(response.content)
                if (!data) throw Error('No analysis found')
                return data
            })
            .catch(handleError('GET', path))
        return content
    }

    async getMeasurement(recordId: string): Promise<InspectionMeasurement> {
        const path = `api/inspection-record/id/${encodeURIComponent(recordId)}/measurement`
        return this.api
            .GET<InspectionMeasurement>(path)
            .then(({ content }) => {
                if (
                    typeof content?.value !== 'number' ||
                    !Number.isFinite(content.value) ||
                    typeof content.unit !== 'string'
                ) {
                    throw new Error('Invalid inspection measurement')
                }
                return content
            })
            .catch(handleError('GET', path))
    }

    async getSaraData(
        inspectionIds?: string[] | null,
        installationCode?: string | null,
        tagId?: string | null,
        analysisType?: AnalysisType | null,
        minDate?: Date | null,
        maxDate?: Date | null
    ): Promise<InspectionData[]> {
        let path: string = 'api/inspection-record?'

        if (inspectionIds) path = path + inspectionIds.map((i) => 'InspectionIds=' + i).join('&') + '&'
        if (installationCode) path = path + 'InstallationCode=' + installationCode + '&'
        if (tagId) path = path + 'Tag=' + tagId + '&'
        if (analysisType) path = path + 'AnalysisTypes=' + [analysisType] + '&'
        if (minDate) path = path + 'MinCreationTime=' + minDate.toISOString() + '&'
        if (maxDate) path = path + 'MaxCreationTime=' + maxDate.toISOString() + '&'
        path = path + 'PageSize=' + inspectionRecordPageSize

        const content = this.api
            .GET<PaginatedInspectionRecords>(path)
            .then((response) => {
                if (!response.content) return []

                return response.content.items.map((r) => inspectionRecordToInspectionData(r)).filter((r) => r !== null)
            })
            .catch(handleError('GET', path))
        return content
    }

    async upsertFeedback(analysisRunId: string, isCorrect: boolean): Promise<Feedback> {
        const path: string = 'api/feedback/analysis-run/' + analysisRunId

        const content = this.api
            .PUT<{ isCorrect: boolean }, Feedback>(path, { isCorrect })
            .then((response) => response.content)
            .catch(handleError('PUT', path))
        return content
    }

    async deleteFeedback(analysisRunId: string): Promise<void> {
        const path: string = 'api/feedback/analysis-run/' + analysisRunId

        await this.api.DELETE(path).catch(handleError('DELETE', path))
    }

    async getMissionRecording(installationCode: string, missionId: string): Promise<MissionRecording> {
        const result = await this.api.GET<MissionRecording>(
            `api/recordings/${encodeURIComponent(installationCode)}/missions/${encodeURIComponent(missionId)}`
        )
        return result.content
    }

    async getMissionRecordingAccess(
        installationCode: string,
        missionId: string,
        cameraKey: string
    ): Promise<MissionRecordingAccess> {
        const result = await this.api.GET<MissionRecordingAccess>(
            `api/recordings/${encodeURIComponent(installationCode)}/missions/${encodeURIComponent(missionId)}/cameras/${encodeURIComponent(cameraKey)}/access`
        )
        return result.content
    }

    async getMissionRecordingMetadata(installationCode: string, missionId: string): Promise<MissionRecordingMetadata> {
        const result = await this.api.GET<MissionRecordingMetadata>(
            `api/recordings/${encodeURIComponent(installationCode)}/missions/${encodeURIComponent(missionId)}/metadata`
        )
        return result.content
    }
}
