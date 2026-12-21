import type { Pose } from './Pose'

export interface CameraRecording {
    cameraId: string
    key: string
    firstFrameAt?: string
    status: string
    error?: string
}

export interface MissionRecording {
    status: string
    gaps: { at: string; reason: string }[]
    cameras: Record<string, CameraRecording>
}

export interface MissionRecordingAccess {
    playbackUrl: string
    downloadUrl: string
    expiresAt: string
}

interface RecordingPoseSample {
    receivedAt: string
    sourceTimestamp?: string | null
    pose: Pose & { frame: string }
    mapName?: string | null
}

export interface MissionRecordingMetadata {
    poseSamples: RecordingPoseSample[]
    cameras: Record<string, CameraRecordingTiming>
}

export interface CameraRecordingTiming {
    status: string
    preservesFrameTiming?: boolean | null
    segmentTimings: RecordingSegmentTiming[]
}

interface RecordingSegmentTiming {
    captureStartAt?: string | null
    videoStartSeconds: number
    durationSeconds: number
}

export interface RecordingSeekRequest {
    timestamp: number
}
