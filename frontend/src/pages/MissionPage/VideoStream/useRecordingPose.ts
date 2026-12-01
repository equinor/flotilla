import { useQuery } from '@tanstack/react-query'
import { useSaraApi } from 'api/UseSaraApi'
import { ApiError } from 'api/ApiError'
import { collectRecordedMapPoses, getRecordedMapPoseAtTime } from './recordingPose'

export const useRecordingPose = (installationCode: string, missionId: string, timestamp: number | undefined) => {
    const saraApi = useSaraApi()
    const { data: poses, isError } = useQuery({
        queryKey: ['missionRecordingPoses', installationCode, missionId],
        queryFn: () => saraApi.getMissionRecordingMetadata(installationCode, missionId),
        select: collectRecordedMapPoses,
        enabled: timestamp !== undefined,
        staleTime: Infinity,
        retry: (count, error) => count < 2 && (!(error instanceof ApiError) || error.statusCode >= 500),
    })

    return poses && !isError ? getRecordedMapPoseAtTime(poses, timestamp) : undefined
}
