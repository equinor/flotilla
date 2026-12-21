import type { CameraRecordingTiming } from 'models/MissionRecording'

export const getRecordingTimestamp = (value: Date | string | undefined): number | undefined => {
    if (!value) return undefined
    const timestamp = new Date(value).getTime()
    return Number.isFinite(timestamp) ? timestamp : undefined
}

export const formatRecordingTime = (seconds: number): string => {
    const wholeSeconds = Math.floor(seconds)
    const minutes = Math.floor(wholeSeconds / 60)
    return `${minutes}:${String(wholeSeconds % 60).padStart(2, '0')}`
}

interface TimedSegment {
    captureStart: number
    videoStart: number
    duration: number
}

export interface RecordingTimeMap {
    segments: TimedSegment[]
    approximateStart?: number
}

export const createRecordingTimeMap = (
    firstFrameAt: string | undefined,
    timing: CameraRecordingTiming | undefined
): RecordingTimeMap => {
    const approximate = { segments: [], approximateStart: getRecordingTimestamp(firstFrameAt) }
    if (!timing?.preservesFrameTiming || !timing.segmentTimings?.length) return approximate

    const segments: TimedSegment[] = []
    for (const { captureStartAt, videoStartSeconds, durationSeconds } of timing.segmentTimings) {
        const captureStart = getRecordingTimestamp(captureStartAt ?? undefined)
        if (
            captureStart === undefined ||
            !Number.isFinite(videoStartSeconds) ||
            videoStartSeconds < 0 ||
            !Number.isFinite(durationSeconds) ||
            durationSeconds <= 0
        )
            continue

        segments.push({ captureStart, videoStart: videoStartSeconds, duration: durationSeconds })
    }
    if (segments.length === 0) return approximate
    segments.sort((a, b) => a.videoStart - b.videoStart)
    return { segments }
}

export interface RecordingPlaybackPosition {
    position: number
    segment?: TimedSegment
}

type PlaybackTarget = RecordingPlaybackPosition | { unavailable: string }

export const getPlaybackTarget = (
    { segments, approximateStart }: RecordingTimeMap,
    timestamp: number,
    videoDuration: number
): PlaybackTarget | undefined => {
    if (segments.length === 0 && approximateStart === undefined) return undefined
    if (!Number.isFinite(videoDuration)) return { unavailable: 'Recording duration unavailable.' }

    if (segments.length === 0 && approximateStart !== undefined) {
        const position = (timestamp - approximateStart) / 1000
        if (position < 0) return { unavailable: 'Recording starts after the selected time.' }
        if (position >= videoDuration) return { unavailable: 'Recording ended before the selected time.' }
        return { position }
    }

    const segment = segments.findLast(({ captureStart, videoStart, duration }) => {
        const elapsed = (timestamp - captureStart) / 1000
        return elapsed >= 0 && elapsed < duration && videoStart + elapsed < videoDuration
    })
    return segment
        ? { position: segment.videoStart + (timestamp - segment.captureStart) / 1000, segment }
        : { unavailable: 'No footage at the selected mission time.' }
}

export const getPlaybackSegment = ({ segments }: RecordingTimeMap, position: number, atVideoEnd = false) => {
    const segment = segments.findLast(({ videoStart }) => position >= videoStart)
    if (!segment) return undefined
    const end = segment.videoStart + segment.duration
    return position < end || (atVideoEnd && position === end) ? segment : undefined
}

export const getMissionTimestamp = (timeMap: RecordingTimeMap, position: number, atVideoEnd = false) => {
    const segment = getPlaybackSegment(timeMap, position, atVideoEnd)
    if (segment) return segment.captureStart + (position - segment.videoStart) * 1000

    const { approximateStart } = timeMap
    return approximateStart === undefined ? undefined : approximateStart + position * 1000
}
