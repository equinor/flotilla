import type { RecordingSeekRequest } from 'models/MissionRecording'
import {
    getMissionTimestamp,
    getPlaybackSegment,
    getPlaybackTarget,
    type RecordingPlaybackPosition,
    type RecordingTimeMap,
} from './recordingTime'

const DRIFT_CORRECTION_SECONDS = 0.3
const LARGE_DRIFT_SECONDS = 2
const PLAYBACK_RATE_ADJUSTMENT = 0.15
const CATCH_UP_RATE = 2
const MAX_RECOVERY_SEEKS = 2

export interface AppliedRecordingSeek {
    request: RecordingSeekRequest
    timeMap: RecordingTimeMap
    timestamp: number
    hasFootage: boolean
    control: 'shared-playing' | 'shared-paused' | 'individual'
}

const getPendingSeekTimestamp = (
    request: RecordingSeekRequest | undefined,
    previous: AppliedRecordingSeek | undefined,
    timeMap: RecordingTimeMap,
    position: number
) => {
    if (!request) return undefined
    if (request !== previous?.request) return request.timestamp
    if (previous.control === 'individual' || timeMap === previous.timeMap) return undefined

    const timestamp = previous.hasFootage ? getMissionTimestamp(previous.timeMap, position) : undefined
    return timestamp ?? previous.timestamp
}

export interface PlaybackRestore {
    position: number
    resume: boolean
}

interface PlaybackRequest {
    timeMap: RecordingTimeMap
    seekRequest?: RecordingSeekRequest
    previous?: AppliedRecordingSeek
    sharedPlaybackTimestamp?: number
    restore?: PlaybackRestore
}

export const resolvePlaybackTarget = (
    video: Pick<HTMLVideoElement, 'currentTime' | 'duration'>,
    { timeMap, seekRequest, previous, sharedPlaybackTimestamp, restore }: PlaybackRequest
) => {
    const currentPosition = restore?.position ?? video.currentTime
    const pendingTimestamp = getPendingSeekTimestamp(seekRequest, previous, timeMap, currentPosition)
    const timestamp = sharedPlaybackTimestamp ?? pendingTimestamp
    const target = timestamp === undefined ? undefined : getPlaybackTarget(timeMap, timestamp, video.duration)
    const footage = target && 'position' in target ? target : undefined
    const unavailableReason = target && 'unavailable' in target ? target.unavailable : undefined

    return {
        timestamp,
        footage,
        unavailableReason,
        restorePosition: restore?.position,
        forceSeek: pendingTimestamp !== undefined || restore !== undefined,
        shouldPlay: sharedPlaybackTimestamp !== undefined ? !!footage : !!restore?.resume && !unavailableReason,
    }
}

export type ResolvedPlaybackTarget = ReturnType<typeof resolvePlaybackTarget>

export class SharedRecordingSync {
    private lastSegment?: RecordingPlaybackPosition['segment']
    private recoverySeeks = 0

    markGap() {
        this.lastSegment = undefined
        this.recoverySeeks = 0
    }

    update(video: HTMLVideoElement, timeMap: RecordingTimeMap, target: RecordingPlaybackPosition, forceSeek: boolean) {
        const { position, segment } = target
        const currentPosition = video.currentTime
        const wrongSegment = segment !== undefined && getPlaybackSegment(timeMap, currentPosition) !== segment
        const changedSegment = this.lastSegment !== segment
        const drift = position - currentPosition
        const canAdjustRate = !video.paused && !video.seeking && video.readyState >= HTMLMediaElement.HAVE_FUTURE_DATA
        const isAligned = Math.abs(drift) <= DRIFT_CORRECTION_SECONDS
        const hasLargeDrift = Math.abs(drift) >= LARGE_DRIFT_SECONDS

        const needsDriftSeek = hasLargeDrift && canAdjustRate && this.recoverySeeks < MAX_RECOVERY_SEEKS
        const shouldSeek =
            forceSeek || (!video.seeking && (wrongSegment || changedSegment || video.paused || needsDriftSeek))

        if (shouldSeek) {
            this.lastSegment = segment
            this.recoverySeeks = forceSeek || changedSegment ? 1 : this.recoverySeeks + 1
        } else if (canAdjustRate && isAligned) {
            this.recoverySeeks = 0
        }

        return {
            shouldSeek,
            playbackRate: canAdjustRate && !shouldSeek && !isAligned ? this.correctionRate(drift) : 1,
            isAligning: this.recoverySeeks > 0 || wrongSegment || hasLargeDrift,
        }
    }

    private correctionRate(drift: number) {
        if (this.recoverySeeks > 0 && drift > 0) return CATCH_UP_RATE
        return 1 + Math.sign(drift) * PLAYBACK_RATE_ADJUSTMENT
    }
}
