import { useCallback, useEffect, useRef, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Button, Icon, Tooltip, Typography } from '@equinor/eds-core-react'
import { help_outline } from '@equinor/eds-icons'
import { useSaraApi } from 'api/UseSaraApi'
import styled from 'styled-components'
import { ApiError } from 'api/ApiError'
import { Mission } from 'models/Mission'
import { RecordingSeekRequest } from 'models/MissionRecording'
import { Icons } from 'utils/icons'
import { RecordingPlayer, RecordingPlayerControls } from './RecordingPlayer'
import { Camera, Cameras, DEFAULT_CAMERA_ASPECT_RATIO } from './CameraLayout'
import { RecordingTimeline } from './RecordingTimeline'
import { getRecordingTimestamp } from './recordingTime'
import type { PlaybackTimestampStore } from './playbackTimestampStore'
import { useLanguageContext } from 'contexts/LanguageContext'
import { SignalREventLabels, useSignalRContext } from 'contexts/SignalRContext'
import { recordingMetadataKey, recordingMetadataQuery } from './recordingMetadataQuery'

const RecordingSection = styled.section`
    display: flex;
    flex-direction: column;
    gap: 1rem;
    min-width: 0;
`

const RecordingHeader = styled.div`
    display: flex;
    align-items: center;
    gap: 0.5rem;
`

const PlaybackControls = styled.div`
    display: flex;
    justify-content: center;
    flex-wrap: wrap;
    gap: 0.75rem;

    > button {
        min-width: 7.5rem;
    }
`

interface MissionRecordingsProps {
    mission: Pick<Mission, 'id' | 'installationCode' | 'startTime' | 'endTime' | 'tasks'>
    playbackTimestamps: PlaybackTimestampStore
}

export const MissionRecordings = ({ mission, playbackTimestamps }: MissionRecordingsProps) => {
    const saraApi = useSaraApi()
    const queryClient = useQueryClient()
    const { registerEvent, connectionReady } = useSignalRContext()
    const { TranslateText } = useLanguageContext()
    const [cameraAspectRatios, setCameraAspectRatios] = useState<Record<string, number>>({})
    const [seekRequest, setSeekRequest] = useState<RecordingSeekRequest>()
    const missionStart = getRecordingTimestamp(mission.startTime)
    const missionEnd = getRecordingTimestamp(mission.endTime)
    const hasTimeline = missionStart !== undefined && missionEnd !== undefined && missionEnd > missionStart
    const [playbackTimestamp, setPlaybackTimestamp] = useState(hasTimeline ? missionStart : undefined)
    const [playbackClock, setPlaybackClock] = useState<{ timestamp: number; startedAt: number }>()
    const [isVideoPlaying, setIsVideoPlaying] = useState(false)
    const players = useRef(new Map<string, RecordingPlayerControls>())
    const referenceCamera = useRef<string | undefined>(undefined)
    const missionId = mission.id
    const installationCode = mission.installationCode
    const { data: recording, error } = useQuery({
        queryKey: ['missionRecordings', missionId],
        queryFn: () => saraApi.getMissionRecording(installationCode, missionId),
        retry: false,
        gcTime: 0,
        networkMode: 'always',
        refetchOnWindowFocus: false,
        refetchOnReconnect: false,
        refetchIntervalInBackground: true,
        refetchInterval: ({ state: { data, error } }) => {
            if (error instanceof ApiError && error.statusCode === 403) return false
            if (error) return 10000
            return data?.status === 'Ready' ? 600000 : 2000
        },
    })
    const isPlaying = playbackClock !== undefined || isVideoPlaying
    const isForbidden = error instanceof ApiError && error.statusCode === 403
    const cameras = Object.values(recording?.cameras ?? {})
    const hasPlayableCamera = !isForbidden && cameras.some((camera) => camera.status === 'Ready')
    const { data: metadata } = useQuery({
        ...recordingMetadataQuery(saraApi, installationCode, missionId),
        enabled: hasPlayableCamera,
        refetchInterval: ({ state }) => {
            if (state.error instanceof ApiError && state.error.statusCode < 500) return false
            const missingReadyCamera = cameras.some(
                ({ cameraId, status }) => status === 'Ready' && state.data?.cameras?.[cameraId]?.status !== 'Ready'
            )
            return missingReadyCamera ? 10000 : false
        },
    })
    const selectedTimestamp =
        hasTimeline && playbackTimestamp !== undefined
            ? Math.max(missionStart, Math.min(missionEnd, playbackTimestamp))
            : playbackTimestamp

    useEffect(() => {
        playbackTimestamps.setTimestamp(hasPlayableCamera ? selectedTimestamp : undefined)
    }, [hasPlayableCamera, playbackTimestamps, selectedTimestamp])

    useEffect(() => () => playbackTimestamps.setTimestamp(undefined), [playbackTimestamps])

    useEffect(() => {
        if (!connectionReady) return
        return registerEvent(SignalREventLabels.missionRecordingReady, (_username: string, message: string) => {
            const { missionId: readyMissionId }: { missionId: string } = JSON.parse(message)
            if (readyMissionId === missionId) {
                queryClient.invalidateQueries({ queryKey: ['missionRecordings', missionId] })
                queryClient.invalidateQueries({ queryKey: recordingMetadataKey(installationCode, missionId) })
            }
        })
    }, [registerEvent, connectionReady, queryClient, installationCode, missionId])

    const seekRecordings = (request: RecordingSeekRequest) => {
        referenceCamera.current = undefined
        setPlaybackTimestamp(request.timestamp)
        setSeekRequest(request)
        if (playbackClock) setPlaybackClock({ timestamp: request.timestamp, startedAt: performance.now() })
    }

    const playRecordings = () => {
        if (!hasTimeline) {
            players.current.forEach((player) => player.play())
            return
        }
        const timestamp =
            playbackTimestamp === undefined || playbackTimestamp >= missionEnd ? missionStart : playbackTimestamp
        referenceCamera.current = undefined
        setPlaybackTimestamp(timestamp)
        setSeekRequest({ timestamp })
        setPlaybackClock({ timestamp, startedAt: performance.now() })
    }

    const pauseRecordings = () => {
        setPlaybackClock(undefined)
        setIsVideoPlaying(false)
        if (playbackClock && playbackTimestamp !== undefined) setSeekRequest({ timestamp: playbackTimestamp })
        players.current.forEach((player) => player.pause())
    }

    const updatePlaybackTimestamp = useCallback(
        (individualSeekCamera?: string) => {
            if (playbackClock) return
            setIsVideoPlaying(Array.from(players.current.values()).some((player) => player.isPlaying()))
            const reference = individualSeekCamera ?? referenceCamera.current
            let unmappedCamera: string | undefined
            for (const [cameraKey, player] of players.current) {
                const progress = player.getPlaybackProgress()
                if (!progress?.playing) continue
                if (progress.timestamp === undefined) {
                    unmappedCamera ??= cameraKey
                    continue
                }
                referenceCamera.current = cameraKey
                setPlaybackTimestamp(progress.timestamp)
                return
            }
            referenceCamera.current = unmappedCamera ?? reference
            if (referenceCamera.current === undefined) return
            const progress = players.current.get(referenceCamera.current)?.getPlaybackProgress()
            if (progress) setPlaybackTimestamp(progress.timestamp)
        },
        [playbackClock]
    )

    useEffect(() => {
        if (!playbackClock || missionEnd === undefined) return

        const timer = setInterval(() => {
            const timestamp = Math.min(
                missionEnd,
                playbackClock.timestamp + performance.now() - playbackClock.startedAt
            )
            setPlaybackTimestamp(timestamp)
            if (timestamp >= missionEnd) {
                setPlaybackClock(undefined)
                setSeekRequest({ timestamp })
                players.current.forEach((player) => player.pause())
            }
        }, 100)
        return () => clearInterval(timer)
    }, [playbackClock, missionEnd])

    if (isForbidden || (!recording && !error)) return null

    const interruptionMessage = TranslateText('Recording interruptions detected; some footage may be missing.')

    return (
        <RecordingSection>
            <RecordingHeader>
                <Typography variant="h2">{TranslateText('Mission camera recordings')}</Typography>
                {!!recording?.gaps.length && (
                    <Tooltip placement="top" title={interruptionMessage}>
                        <Button variant="ghost_icon">
                            <Icon data={help_outline} />
                        </Button>
                    </Tooltip>
                )}
            </RecordingHeader>
            {(error || recording?.status !== 'Ready') && (
                <Typography role="status">
                    {error ? 'Recordings unavailable.' : (recording?.status ?? 'Loading recordings…')}
                </Typography>
            )}
            <Cameras>
                {cameras.map((camera) => (
                    <Camera
                        key={camera.key}
                        $aspectRatio={cameraAspectRatios[camera.key] ?? DEFAULT_CAMERA_ASPECT_RATIO}
                    >
                        {camera.status !== 'Ready' && <Typography variant="h5">{camera.cameraId}</Typography>}
                        {(camera.status !== 'Ready' || camera.error) && (
                            <Typography>
                                {camera.status}
                                {camera.error ? `: ${camera.error}` : ''}
                            </Typography>
                        )}
                        {camera.status === 'Ready' && (
                            <RecordingPlayer
                                ref={(player) => {
                                    if (player) players.current.set(camera.key, player)
                                    else players.current.delete(camera.key)
                                }}
                                installationCode={installationCode}
                                missionId={missionId}
                                camera={camera}
                                timing={metadata?.cameras?.[camera.cameraId]}
                                seekRequest={seekRequest}
                                sharedPlaybackTimestamp={playbackClock ? playbackTimestamp : undefined}
                                onPlaybackProgress={updatePlaybackTimestamp}
                                onAspectRatioChange={(aspectRatio) =>
                                    setCameraAspectRatios((ratios) => ({ ...ratios, [camera.key]: aspectRatio }))
                                }
                            />
                        )}
                    </Camera>
                ))}
            </Cameras>
            {hasPlayableCamera && (
                <>
                    <RecordingTimeline
                        mission={mission}
                        seekRequest={seekRequest}
                        playbackTimestamp={playbackTimestamp}
                        onSeek={seekRecordings}
                    />
                    <PlaybackControls>
                        <Button onClick={isPlaying ? pauseRecordings : playRecordings}>
                            <Icon name={isPlaying ? Icons.PauseStandard : Icons.PlayStandard} />
                            {TranslateText(isPlaying ? 'Pause' : 'Play')}
                        </Button>
                    </PlaybackControls>
                </>
            )}
        </RecordingSection>
    )
}
