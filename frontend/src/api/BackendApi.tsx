import { RobotWithoutTelemetry } from 'models/Robot'
import { BackendAPICaller } from './ApiCaller'
import { handleError } from './ApiError'
import { MediaStreamConfig } from 'models/VideoStream'
import { MissionRunQueryParameters } from 'models/MissionRunQueryParameters'
import { PaginatedResponse, PaginationHeader, PaginationHeaderName } from 'models/PaginatedResponse'
import { Mission } from 'models/Mission'
import { MissionDefinition } from 'models/MissionDefinition'
import { MissionDefinitionQueryParameters } from 'models/MissionDefinitionQueryParameters'
import { InspectionArea } from 'models/InspectionArea'
import { MissionDefinitionUpdateForm } from 'models/MissionDefinitionUpdateForm'
import { filterRobots } from 'utils/filtersAndSorts'
import { PointillaMapInfo } from 'models/PointillaMapInfo'
import { Installation } from 'models/Installation'
import { FeedbackQuery } from 'models/Feedback'
import { AutoScheduleOccurrence } from 'models/AutoScheduleOccurrence'

export class BackendApi {
    constructor(private readonly api: BackendAPICaller) {}

    async submitFeedback(feedback: FeedbackQuery): Promise<void> {
        const path = 'submit-feedback'
        await this.api.POST<FeedbackQuery, void>(path, feedback).catch(handleError('POST', path))
    }

    async postControlMissionRequest(path: string, robotId: string): Promise<void> {
        const body = { robotId: robotId }
        await this.api.POST(path, body).catch(handleError('POST', path))
    }

    async getEnabledRobots(installationCode: string): Promise<RobotWithoutTelemetry[]> {
        const { content } = await this.api.GET<RobotWithoutTelemetry[]>(`installations/${installationCode}/robots`)
        return content.filter((robot) => !robot.deprecated)
    }

    async getRobotById(installationCode: string, robotId: string): Promise<RobotWithoutTelemetry> {
        const path: string = `installations/${installationCode}/robots/${robotId}`
        const result = await this.api.GET<RobotWithoutTelemetry>(path).catch(handleError('GET', path))
        return result.content
    }

    async getRobotMediaConfig(installationCode: string, robotId: string): Promise<MediaStreamConfig | null> {
        const path: string = `installations/${installationCode}/media-stream/${robotId}`
        const result = await this.api.GET<MediaStreamConfig | null>(path)
        return result.content
    }

    async getMissionRuns(parameters: MissionRunQueryParameters): Promise<PaginatedResponse<Mission>> {
        let path: string = `installations/${parameters.installationCode}/missions/runs?`

        if (parameters.statuses) {
            parameters.statuses.forEach((status) => {
                path = path + 'Statuses=' + status + '&'
            })
        }
        if (parameters.inspectionTypes) {
            parameters.inspectionTypes.forEach((inspectionType) => {
                path = path + 'InspectionTypes=' + inspectionType + '&'
            })
        }

        if (parameters.inspectionArea) path = path + 'InspectionArea=' + parameters.inspectionArea + '&'
        if (parameters.pageNumber) path = path + 'PageNumber=' + parameters.pageNumber + '&'
        if (parameters.pageSize) path = path + 'PageSize=' + parameters.pageSize + '&'
        if (parameters.orderBy) path = path + 'OrderBy=' + parameters.orderBy + '&'
        if (parameters.robotId) path = path + 'RobotId=' + parameters.robotId + '&'
        if (parameters.missionId) path = path + 'MissionId=' + parameters.missionId + '&'
        if (parameters.nameSearch) path = path + 'NameSearch=' + parameters.nameSearch + '&'
        if (parameters.robotNameSearch) path = path + 'RobotNameSearch=' + parameters.robotNameSearch + '&'
        if (parameters.tagSearch) path = path + 'TagSearch=' + parameters.tagSearch + '&'
        if (parameters.minStartTime) path = path + 'MinStartTime=' + parameters.minStartTime + '&'
        if (parameters.maxStartTime) path = path + 'MaxStartTime=' + parameters.maxStartTime + '&'
        if (parameters.minEndTime) path = path + 'MinEndTime=' + parameters.minEndTime + '&'
        if (parameters.maxEndTime) path = path + 'MaxEndTime=' + parameters.maxEndTime + '&'
        if (parameters.minCreationTime) path = path + 'MinCreationTime=' + parameters.minCreationTime + '&'
        if (parameters.maxCreationTime) path = path + 'MaxCreationTime=' + parameters.maxCreationTime + '&'

        const result = await this.api.GET<Mission[]>(path).catch(handleError('GET', path))
        if (!result.headers.has(PaginationHeaderName)) {
            console.error('No Pagination header received ("' + PaginationHeaderName + '")')
        }
        const pagination: PaginationHeader = JSON.parse(result.headers.get(PaginationHeaderName)!)
        return { pagination: pagination, content: result.content }
    }

    async getMissionDefinitions(
        parameters: MissionDefinitionQueryParameters
    ): Promise<PaginatedResponse<MissionDefinition>> {
        let path: string = `installations/${parameters.installationCode}/missions/definitions?`

        if (parameters.inspectionArea) path = path + 'InspectionArea=' + parameters.inspectionArea + '&'
        if (parameters.pageNumber) path = path + 'PageNumber=' + parameters.pageNumber + '&'
        if (parameters.pageSize) path = path + 'PageSize=' + parameters.pageSize + '&'
        if (parameters.orderBy) path = path + 'OrderBy=' + parameters.orderBy + '&'
        if (parameters.nameSearch) path = path + 'NameSearch=' + parameters.nameSearch + '&'

        const result = await this.api.GET<MissionDefinition[]>(path).catch(handleError('GET', path))
        if (!result.headers.has(PaginationHeaderName)) {
            console.error('No Pagination header received ("' + PaginationHeaderName + '")')
        }
        const pagination: PaginationHeader = JSON.parse(result.headers.get(PaginationHeaderName)!)
        return { pagination: pagination, content: result.content }
    }

    async getMissionDefinitionsInInspectionArea(
        installationCode: string,
        inspectionArea: InspectionArea
    ): Promise<MissionDefinition[]> {
        const path: string = `installations/${installationCode}/inspectionAreas/${inspectionArea.id}/mission-definitions`

        const result = await this.api.GET<MissionDefinition[]>(path).catch(handleError('GET', path))
        return result.content
    }

    async updateMissionDefinition(
        installationCode: string,
        id: string,
        form: MissionDefinitionUpdateForm
    ): Promise<MissionDefinition> {
        const path: string = `installations/${installationCode}/missions/definitions/${id}`
        const result = await this.api
            .PATCH<MissionDefinitionUpdateForm, MissionDefinition>(path, form)
            .catch(handleError('PATCH', path))
        return result.content
    }

    async deleteMissionDefinition(installationCode: string, id: string) {
        const path: string = `installations/${installationCode}/missions/definitions/${id}`
        await this.api.DELETE(path, '').catch(handleError('DELETE', path))
    }

    async getMissionDefinitionById(installationCode: string, missionId: string): Promise<MissionDefinition> {
        const path: string = `installations/${installationCode}/missions/definitions/${missionId}`
        const result = await this.api.GET<MissionDefinition>(path).catch(handleError('GET', path))
        return result.content
    }

    async getMissionRunById(installationCode: string, missionId: string): Promise<Mission> {
        const path: string = `installations/${installationCode}/missions/runs/${missionId}`
        const result = await this.api.GET<Mission>(path).catch(handleError('GET', path))
        return result.content
    }

    async getMissionRunByTaskId(installationCode: string, taskId: string): Promise<Mission> {
        const path: string = `installations/${installationCode}/missions/runs/task/${taskId}`
        const result = await this.api.GET<Mission>(path).catch(handleError('GET', path))
        return result.content
    }

    async scheduleMissionDefinition(
        installationCode: string,
        missionDefinitionId: string,
        robotId: string
    ): Promise<Mission> {
        const path: string = `installations/${installationCode}/missions/schedule/${missionDefinitionId}`
        const robots: RobotWithoutTelemetry[] = await this.getEnabledRobots(installationCode)
        const desiredRobot = filterRobots(robots, robotId)
        const body = {
            robotId: desiredRobot[0].id,
        }
        const result = await this.api.POST<unknown, Mission>(path, body).catch(handleError('POST', path))
        return result.content
    }

    async deleteMission(installationCode: string, missionId: string) {
        const path: string = `installations/${installationCode}/missions/runs/${missionId}`
        return await this.api.DELETE(path, '').catch(handleError('DELETE', path))
    }

    async deleteAllMissions(installationCode: string) {
        const path: string = `installations/${installationCode}/missions/runs/queued-missions`
        return await this.api.DELETE(path, '').catch(handleError('DELETE', path))
    }

    async pauseMission(installationCode: string, robotId: string): Promise<void> {
        const path: string = `installations/${installationCode}/robots/${robotId}/pause`
        return this.postControlMissionRequest(path, robotId).catch(handleError('POST', path))
    }

    async resumeMission(installationCode: string, robotId: string): Promise<void> {
        const path: string = `installations/${installationCode}/robots/${robotId}/resume`
        return this.postControlMissionRequest(path, robotId).catch(handleError('POST', path))
    }

    async stopMission(installationCode: string, robotId: string): Promise<void> {
        const path: string = `installations/${installationCode}/robots/${robotId}/stop`
        return this.postControlMissionRequest(path, robotId).catch(handleError('POST', path))
    }

    async getInspectionAreas(installationCode: string): Promise<InspectionArea[]> {
        const path: string = `installations/${installationCode}/inspectionAreas`
        const result = await this.api.GET<InspectionArea[]>(path).catch(handleError('GET', path))
        return result.content
    }

    async getInspectionAreasByInstallationCode(installationCode: string): Promise<InspectionArea[]> {
        const path: string = `installations/${installationCode}/inspectionAreas`
        const result = await this.api.GET<InspectionArea[]>(path).catch(handleError('GET', path))
        return result.content
    }

    async getInspectionAreaById(installationCode: string, id: string): Promise<InspectionArea> {
        const path: string = `installations/${installationCode}/inspectionAreas/${id}`
        const result = await this.api.GET<InspectionArea>(path).catch(handleError('GET', path))
        return result.content
    }

    async getInstallations(): Promise<Installation[]> {
        const path: string = 'installations'
        const result = await this.api.GET<Installation[]>(path).catch(handleError('GET', path))
        return result.content
    }

    async reRunMission(
        installationCode: string,
        missionId: string,
        failedTasksOnly: boolean = false
    ): Promise<Mission> {
        const mission = await this.getMissionRunById(installationCode, missionId)

        if (failedTasksOnly) {
            const path = `installations/${installationCode}/missions/rerun/${mission.id}`
            const body = {
                robotId: mission.robot.id,
            }
            const result = await this.api.POST<unknown, Mission>(path, body).catch(handleError('POST', path))
            return result.content
        } else {
            return this.scheduleMissionDefinition(installationCode, mission.missionId!, mission.robot.id)
        }
    }

    async sendRobotsToDockingPosition(installationCode: string) {
        const path: string = `installations/${installationCode}/emergency-action/abort-current-missions-and-send-all-robots-to-safe-zone`
        const body = {}

        const result = await this.api.POST<unknown, unknown>(path, body).catch(handleError('POST', path))
        return result.content
    }

    async clearEmergencyState(installationCode: string) {
        const path: string = `installations/${installationCode}/emergency-action/clear-emergency-state`
        const body = {}

        const result = await this.api.POST<unknown, unknown>(path, body).catch(handleError('POST', path))
        return result.content
    }

    async returnRobotToHome(installationCode: string, robotId: string) {
        const path: string = `installations/${installationCode}/return-to-home/schedule-return-to-home/${robotId}`
        const body = {}

        const result = await this.api.POST<unknown, unknown>(path, body).catch(handleError('POST', path))
        return result.content
    }

    async setMaintenanceMode(installationCode: string, robotId: string) {
        const path: string = `installations/${installationCode}/robots/set-maintenance-mode/${robotId}`
        const body = {}

        const result = await this.api.POST<unknown, unknown>(path, body).catch(handleError('POST', path))
        return result.content
    }

    async releaseMaintenanceMode(installationCode: string, robotId: string) {
        const path: string = `installations/${installationCode}/robots/release-maintenance-mode/${robotId}`
        const body = {}

        const result = await this.api.POST<unknown, unknown>(path, body).catch(handleError('POST', path))
        return result.content
    }

    async getAutoScheduleOccurrences(installationCode: string): Promise<AutoScheduleOccurrence[]> {
        const path = `installations/${encodeURIComponent(installationCode)}/missions/definitions/auto-scheduled`
        const result = await this.api.GET<AutoScheduleOccurrence[]>(path).catch(handleError('GET', path))
        return result.content
    }

    async skipAutoScheduledMission(installationCode: string, missionId: string, scheduledAt: string): Promise<void> {
        const path: string = `installations/${installationCode}/missions/definitions/${missionId}/skip-auto-mission`
        const body = { scheduledAt }

        await this.api.PUT(path, body).catch(handleError('PUT', path))
    }

    async unskipAutoScheduledMission(installationCode: string, missionId: string, skipId: string): Promise<void> {
        const path = `installations/${installationCode}/missions/definitions/${missionId}/auto-schedule-skips/${encodeURIComponent(skipId)}`
        await this.api.DELETE(path).catch(handleError('DELETE', path))
    }

    async releaseInterventionNeeded(installationCode: string, robotId: string): Promise<void> {
        const path: string = `installations/${installationCode}/robots/${robotId}/release-intervention-needed`
        await this.api.POST(path, {}).catch(handleError('POST', path))
    }

    async getFloorMapTiles(
        installationCode: string,
        plantCode: string,
        floorId: string,
        zoomLevel: number,
        x: number,
        y: number
    ): Promise<Blob> {
        const path: string = `installations/${installationCode}/pointilla/map/tiles/${plantCode}/${floorId}/${zoomLevel}/${x}/${y}`
        return await this.api
            .GET_BLOB(path)
            .then((r) => r.content)
            .catch(handleError('GET', path))
    }

    async getFloorMapInfo(installationCode: string, plantCode: string, floorId: string): Promise<PointillaMapInfo> {
        const path: string = `installations/${installationCode}/pointilla/map/${plantCode}/${floorId}`
        return await this.api
            .GET<PointillaMapInfo>(path)
            .then((response) => response.content)
            .catch(handleError('GET', path))
    }

    async getFloorMapTileByPath(
        path: string,
        opts?: { headers?: Record<string, string>; signal?: AbortSignal }
    ): Promise<Blob> {
        return await this.api
            .GET_BLOB(path, opts)
            .then((response) => response.content)
            .catch(handleError('GET', path))
    }
}
