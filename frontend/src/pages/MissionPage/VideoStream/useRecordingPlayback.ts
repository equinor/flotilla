import { useEffect, useEffectEvent, useRef, useState } from 'react'
import type { RecordingSeekRequest } from 'models/MissionRecording'
import type { RecordingTimeMap } from './recordingTime'
import {
    resolvePlaybackTarget,
    SharedRecordingSync,
    type AppliedRecordingSeek,
    type PlaybackRestore,
    type ResolvedPlaybackTarget,
} from './recordingPlaybackSync'

export const useRecordingPlayback = (
    playbackUrl: string | undefined,
    timeMap: RecordingTimeMap,
    seekRequest: RecordingSeekRequest | undefined,
    sharedPlaybackTimestamp: number | undefined
) => {
    const videoRef = useRef<HTMLVideoElement>(null)
    const appliedSeek = useRef<AppliedRecordingSeek | undefined>(undefined)
    const programmaticSeek = useRef<number | undefined>(undefined)
    const individualSeek = useRef(false)
    const restoreAfterLoad = useRef<PlaybackRestore | undefined>(undefined)
    const loadingSource = useRef(false)
    const [sharedSync] = useState(() => new SharedRecordingSync())
    const [seekMessage, setSeekMessage] = useState<string>()
    const [playbackFailed, setPlaybackFailed] = useState(false)
    const isSharedPlayback = sharedPlaybackTimestamp !== undefined

    useEffect(() => {
        const video = videoRef.current
        if (!video || !isSharedPlayback) return

        const individualPlaybackRate = video.playbackRate
        return () => {
            if (video.playbackRate !== individualPlaybackRate) video.playbackRate = individualPlaybackRate
        }
    }, [isSharedPlayback])

    const seekVideoTo = (video: HTMLVideoElement, position: number) => {
        if (video.currentTime === position) return
        video.currentTime = position
        programmaticSeek.current = video.currentTime
    }

    const synchronizePlayback = (video: HTMLVideoElement, target: ResolvedPlaybackTarget) => {
        if (target.unavailableReason) {
            sharedSync.markGap()
            video.pause()
            return
        }
        if (!target.footage) {
            if (target.restorePosition !== undefined) seekVideoTo(video, target.restorePosition)
            return
        }

        const sync = isSharedPlayback ? sharedSync.update(video, timeMap, target.footage, target.forceSeek) : undefined
        if (!sync || sync.shouldSeek) seekVideoTo(video, target.footage.position)
        return sync
    }

    const updateAppliedSeek = (video: HTMLVideoElement, target: ResolvedPlaybackTarget, isAligning: boolean) => {
        if (target.timestamp === undefined) return
        setSeekMessage(target.unavailableReason ?? (isAligning ? 'Aligning recording…' : undefined))
        if (!seekRequest) return

        const continuesPlaying = !target.unavailableReason && (!video.paused || target.shouldPlay)
        appliedSeek.current = {
            request: seekRequest,
            timeMap,
            timestamp: target.timestamp,
            hasFootage: !!target.footage,
            control: continuesPlaying ? 'shared-playing' : 'shared-paused',
        }
    }

    const resumePlayback = (video: HTMLVideoElement) => {
        if (!video.paused || video.error) return
        if (appliedSeek.current?.control === 'shared-paused') appliedSeek.current.control = 'shared-playing'
        void video.play().catch(() => undefined)
    }

    const isUsingIndividualControls = () => !isSharedPlayback && !loadingSource.current

    const handleSeeking = useEffectEvent((video: HTMLVideoElement) => {
        individualSeek.current = isUsingIndividualControls() && video.currentTime !== programmaticSeek.current
        if (individualSeek.current && appliedSeek.current) appliedSeek.current.control = 'individual'
    })

    const handlePlay = useEffectEvent((video: HTMLVideoElement) => {
        if (isUsingIndividualControls() && !video.paused && appliedSeek.current?.control === 'shared-paused') {
            appliedSeek.current.control = 'individual'
        }
    })

    const handlePause = useEffectEvent(() => {
        if (isUsingIndividualControls() && appliedSeek.current?.control === 'shared-playing') {
            appliedSeek.current.control = 'shared-paused'
        }
    })

    const applyPlaybackPosition = useEffectEvent((video: HTMLVideoElement) => {
        if (video.seeking) handleSeeking(video)
        const target = resolvePlaybackTarget(video, {
            timeMap,
            seekRequest,
            previous: appliedSeek.current,
            sharedPlaybackTimestamp,
            restore: restoreAfterLoad.current,
        })
        restoreAfterLoad.current = undefined

        const sync = synchronizePlayback(video, target)
        const playbackRate = sync?.playbackRate ?? 1
        if (isSharedPlayback && video.playbackRate !== playbackRate) video.playbackRate = playbackRate
        updateAppliedSeek(video, target, sync?.isAligning ?? false)
        if (target.shouldPlay) resumePlayback(video)
    })

    useEffect(() => {
        const video = videoRef.current
        if (!video || !playbackUrl) return
        const controller = new AbortController()
        const options = { signal: controller.signal }

        const handleLoadedMetadata = () => {
            loadingSource.current = false
            setPlaybackFailed(false)
            applyPlaybackPosition(video)
        }

        const handleSeeked = () => {
            if (!video.seeking) programmaticSeek.current = undefined
        }

        video.addEventListener('loadedmetadata', handleLoadedMetadata, options)
        video.addEventListener('seeking', () => handleSeeking(video), options)
        video.addEventListener('seeked', handleSeeked, options)
        video.addEventListener('play', () => handlePlay(video), options)
        video.addEventListener('pause', handlePause, options)
        return () => controller.abort()
    }, [playbackUrl])

    useEffect(() => {
        const video = videoRef.current
        if (!video || !playbackUrl || video.getAttribute('src') === playbackUrl) return

        if (!loadingSource.current && video.readyState >= HTMLMediaElement.HAVE_METADATA) {
            restoreAfterLoad.current = { position: video.currentTime, resume: !video.paused && !video.ended }
        }
        loadingSource.current = true
        individualSeek.current = false
        programmaticSeek.current = undefined
        video.src = playbackUrl
    }, [playbackUrl])

    useEffect(() => {
        const video = videoRef.current
        if (!video || !playbackUrl || loadingSource.current || video.readyState < HTMLMediaElement.HAVE_METADATA) return
        applyPlaybackPosition(video)
    }, [playbackUrl, timeMap, seekRequest, sharedPlaybackTimestamp])

    return {
        videoRef,
        isIndividualSeek: () => individualSeek.current,
        seekMessage,
        playbackFailed,
        reportPlaybackError: () => setPlaybackFailed(true),
        pausePlayback: () => {
            if (restoreAfterLoad.current) restoreAfterLoad.current.resume = false
            videoRef.current?.pause()
        },
    }
}
