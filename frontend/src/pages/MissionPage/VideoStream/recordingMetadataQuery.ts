import { queryOptions } from '@tanstack/react-query'
import { ApiError } from 'api/ApiError'
import type { SaraApi } from 'api/SaraApi'

export const recordingMetadataKey = (installationCode: string, missionId: string) =>
    ['missionRecordingMetadata', installationCode, missionId] as const

export const recordingMetadataQuery = (saraApi: SaraApi, installationCode: string, missionId: string) =>
    queryOptions({
        queryKey: recordingMetadataKey(installationCode, missionId),
        queryFn: () => saraApi.getMissionRecordingMetadata(installationCode, missionId),
        staleTime: Infinity,
        retry: (count, error) => count < 2 && (!(error instanceof ApiError) || error.statusCode >= 500),
    })
