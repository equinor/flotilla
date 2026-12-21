import { useQuery } from '@tanstack/react-query'
import { useSaraApi } from 'api/UseSaraApi'
import { collectRecordedMapPoses, getRecordedMapPoseAtTime } from './recordingPose'
import { recordingMetadataQuery } from './recordingMetadataQuery'

export const useRecordingPose = (installationCode: string, missionId: string, timestamp: number | undefined) => {
    const saraApi = useSaraApi()
    const { data: poses, isError } = useQuery({
        ...recordingMetadataQuery(saraApi, installationCode, missionId),
        select: collectRecordedMapPoses,
        enabled: timestamp !== undefined,
    })

    return poses && !isError ? getRecordedMapPoseAtTime(poses, timestamp) : undefined
}
