import type { MissionRecordingMetadata } from 'models/MissionRecording'
import type { Orientation } from 'models/Orientation'
import { getRecordingTimestamp } from './recordingTime'

export interface RecordedMapPose {
    x: number
    y: number
    yawRadians: number
}

interface TimedMapPose extends RecordedMapPose {
    timestamp: number
    mapName?: string
}

const quaternionToYawRadians = ({ x, y, z, w }: Orientation) => Math.atan2(2 * (w * z + x * y), 1 - 2 * (y * y + z * z))

export const collectRecordedMapPoses = (metadata: MissionRecordingMetadata): TimedMapPose[] => {
    const posesByTime = new Map<number, TimedMapPose>()
    for (const sample of metadata.poseSamples ?? []) {
        const timestamp =
            getRecordingTimestamp(sample.receivedAt) ?? getRecordingTimestamp(sample.sourceTimestamp ?? undefined)
        if (sample.pose.frame !== 'asset' || timestamp === undefined) continue

        const { x, y } = sample.pose.position
        const orientation = sample.pose.orientation
        if (![x, y, orientation.x, orientation.y, orientation.z, orientation.w].every(Number.isFinite)) continue

        posesByTime.set(timestamp, {
            timestamp,
            x,
            y,
            yawRadians: quaternionToYawRadians(orientation),
            mapName: sample.mapName ?? undefined,
        })
    }
    return [...posesByTime.values()].sort((a, b) => a.timestamp - b.timestamp)
}

export const getRecordedMapPoseAtTime = (
    poses: TimedMapPose[],
    timestamp: number | undefined
): RecordedMapPose | undefined => {
    if (timestamp === undefined || !Number.isFinite(timestamp)) return undefined

    const nextIndex = poses.findIndex((pose) => pose.timestamp >= timestamp)
    if (nextIndex === -1) return undefined

    const next = poses[nextIndex]
    if (next.timestamp === timestamp) return next

    const previous = poses[nextIndex - 1]
    if (!previous || previous.mapName !== next.mapName) return undefined

    const fraction = (timestamp - previous.timestamp) / (next.timestamp - previous.timestamp)
    const delta = next.yawRadians - previous.yawRadians
    const shortestTurn = Math.atan2(Math.sin(delta), Math.cos(delta))
    return {
        x: previous.x + (next.x - previous.x) * fraction,
        y: previous.y + (next.y - previous.y) * fraction,
        yawRadians: previous.yawRadians + shortestTurn * fraction,
    }
}
