import { tokens } from '@equinor/eds-tokens'
import { divIcon } from 'leaflet'
import { useMemo } from 'react'
import { Marker } from 'react-leaflet'
import type { RecordedMapPose } from '../VideoStream/recordingPose'

export const RecordedRobotMarker = ({ pose: { x, y, yawRadians } }: { pose: RecordedMapPose }) => {
    const icon = useMemo(() => {
        const rotationDegrees = (-yawRadians * 180) / Math.PI
        return divIcon({
            className: 'recorded-robot-marker',
            iconSize: [28, 28],
            iconAnchor: [14, 14],
            html: `<svg width="28" height="28" viewBox="0 0 28 28" aria-hidden="true">
                <circle cx="14" cy="14" r="12" fill="${tokens.colors.interactive.primary__resting.hex}" stroke="white" stroke-width="2" />
                <path d="M8 14H20 M15 9L20 14L15 19" transform="rotate(${rotationDegrees.toFixed(1)} 14 14)"
                    fill="none" stroke="white" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" />
            </svg>`,
        })
    }, [yawRadians])

    return <Marker position={[y, x]} icon={icon} interactive={false} keyboard={false} />
}
