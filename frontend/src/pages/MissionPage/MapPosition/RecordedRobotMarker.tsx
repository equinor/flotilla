import { tokens } from '@equinor/eds-tokens'
import { divIcon } from 'leaflet'
import { useMemo, useSyncExternalStore } from 'react'
import { Marker } from 'react-leaflet'
import type { PlaybackTimestampStore } from '../VideoStream/playbackTimestampStore'
import { useRecordingPose } from '../VideoStream/useRecordingPose'

interface RecordedRobotMarkerProps {
    installationCode: string
    missionId: string
    playbackTimestamps: PlaybackTimestampStore
}

export const RecordedRobotMarker = ({ installationCode, missionId, playbackTimestamps }: RecordedRobotMarkerProps) => {
    const timestamp = useSyncExternalStore(playbackTimestamps.subscribe, playbackTimestamps.getTimestamp)
    const pose = useRecordingPose(installationCode, missionId, timestamp)
    const rotationDegrees = pose ? Math.round((-pose.yawRadians * 180) / Math.PI) : 0

    const icon = useMemo(
        () =>
            divIcon({
                className: 'recorded-robot-marker',
                iconSize: [28, 28],
                iconAnchor: [14, 14],
                html: `<svg width="28" height="28" viewBox="0 0 28 28" aria-hidden="true">
                <circle cx="14" cy="14" r="12" fill="${tokens.colors.interactive.primary__resting.hex}" stroke="white" stroke-width="2" />
                <path d="M8 14H20 M15 9L20 14L15 19" transform="rotate(${rotationDegrees} 14 14)"
                    fill="none" stroke="white" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" />
            </svg>`,
            }),
        [rotationDegrees]
    )

    if (!pose) return null
    return <Marker position={[pose.y, pose.x]} icon={icon} interactive={false} keyboard={false} />
}
