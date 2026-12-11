import { MapContainer, Polygon } from 'react-leaflet'
import AuthTileLayer from './PointillaMap'
import 'leaflet/dist/leaflet.css'
import L, { LatLngBoundsExpression } from 'leaflet'
import { ReactNode, useEffect, useRef, useState, useContext } from 'react'
import { InstallationContext } from 'contexts/InstallationContext'
import { PointillaMapInfo } from 'models/PointillaMapInfo'
import styled, { createGlobalStyle } from 'styled-components'
import { MapCompass } from 'utils/MapCompass'
import { addTaskMarkers, getInspectionMarkers, getRobotMarker, getTaskDefinitionMarkers } from './PointillaMapMarkers'
import { useAllRobotPosesTelemetry, useRobotTelemetry } from 'hooks/useRobotTelemetry'
import { InspectionArea, PolygonPoint } from 'models/InspectionArea'
import 'utils/leaflet-overrides.css'
import { useBackendApi } from 'api/UseBackendApi'
import { useAssetContext } from 'contexts/AssetContext'
import { MissionTaskDefinition } from 'models/MissionDefinition'
import { RobotWithoutTelemetry } from 'models/Robot'
import { Pose } from 'models/Pose'
import { Task } from 'models/Task'
import { InspectionData } from 'models/InspectionRecord'

export const LeafletTooltipStyles = createGlobalStyle`
    .leaflet-tooltip.circleLabel {
    background: transparent !important;
    border: none !important;
    box-shadow: none !important;
    }

    .leaflet-container {
        font-family: Equinor;
        font-size: 16px;
        text-align: center;
    }

    .leaflet-control-zoom {
        box-shadow: none;
        opacity: 0.8;
    }

`
const MapRoot = styled.div`
    position: relative;
    width: 100%;
    max-width: 500px;
`

const StyledMapContainer = styled(MapContainer)`
    height: 500px;
    width: 100%;
    position: relative;
    z-index: 0;
`

type PlantMapProps = {
    plantCode: string
    floorId: string
    tasks: Task[]
    robot: RobotWithoutTelemetry
    showLiveRobotPosition: boolean
    recordedRobotMarker?: ReactNode
}

type MissionDefinitionPlantMapProps = {
    plantCode: string
    floorId: string
    tasks: MissionTaskDefinition[]
}

type PlantPolygonMapProps = {
    inspectionArea: InspectionArea
    floorId: string
}

const setMapOptions = (map: L.Map, info: PointillaMapInfo) => {
    const mapWidth = info.xMax - info.xMin
    const mapHeight = info.yMax - info.yMin
    const scaleFactorX = info.tileSize / mapWidth
    const scaleFactorY = info.tileSize / mapHeight
    const originX = -info.xMin * scaleFactorX
    const originY = info.yMin * scaleFactorY
    const customTransformation = new L.Transformation(scaleFactorX, originX, -scaleFactorY, info.tileSize + originY)
    const plantCrs = L.extend({}, L.CRS.Simple, {
        transformation: customTransformation,
    })

    const bounds: LatLngBoundsExpression = [
        [info.yMin, info.xMin],
        [info.yMax, info.xMax],
    ]
    map.options.crs = plantCrs

    map.fitBounds(bounds)
    map.setMaxBounds(bounds)
    map.options.maxBoundsViscosity = 1.0
    map.options.minZoom = info.zoomMin
    map.options.maxZoom = info.zoomMax
}

const updateIntervalRobotAuraInMS = 50

const useInvalidateMapSize = (map: L.Map | null) => {
    useEffect(() => {
        if (!map || typeof ResizeObserver === 'undefined') return
        const container = map.getContainer()
        const observer = new ResizeObserver(() => {
            map.invalidateSize({ animate: false })
        })
        observer.observe(container)
        return () => observer.disconnect()
    }, [map])
}

export const useRobotMarkers = (map: L.Map | null, robotPoses: Pose[]) => {
    useEffect(() => {
        if (!map || robotPoses.length < 1) return
        const drawMarkers = () => robotPoses.flatMap((pose) => getRobotMarker(map, pose))
        let robotMarkers = drawMarkers()
        const timer = setInterval(() => {
            robotMarkers.forEach((marker) => marker.remove())
            robotMarkers = drawMarkers()
        }, updateIntervalRobotAuraInMS)
        return () => {
            clearInterval(timer)
            robotMarkers.forEach((marker) => marker.remove())
        }
    }, [map, robotPoses])
}

const LiveRobotMarker = ({ map, robot }: { map: L.Map | null; robot: RobotWithoutTelemetry }) => {
    const { robotPose } = useRobotTelemetry(robot)
    useRobotMarkers(map, robotPose ? [robotPose] : [])
    return null
}

export function PlantMap({
    plantCode,
    floorId,
    tasks,
    robot,
    showLiveRobotPosition,
    recordedRobotMarker,
}: PlantMapProps) {
    const [mapInfo, setMapInfo] = useState<PointillaMapInfo | undefined>(undefined)
    const [map, setMap] = useState<L.Map | null>(null)
    const backendApi = useBackendApi()
    const { installation } = useContext(InstallationContext)
    const expandedTaskGroups = useRef(new Set<string>())

    const loadMap = async () => {
        if (!map) return
        backendApi
            .getFloorMapInfo(installation.installationCode, plantCode, floorId)
            .then((info) => {
                setMapInfo(info)
                if (info) setMapOptions(map, info)
            })
            .catch((error) => {
                console.error('Error loading map:', error)
            })
    }

    useEffect(() => {
        loadMap()
    }, [plantCode, floorId, map])

    useEffect(() => {
        if (!tasks?.length || !map || !mapInfo) return
        map.fitBounds(L.latLngBounds(tasks.map((task) => [task.targetPosition.y, task.targetPosition.x])))
    }, [mapInfo, map])

    useEffect(() => {
        if (!tasks?.length || !map || !mapInfo) return
        return addTaskMarkers(map, tasks, expandedTaskGroups.current)
    }, [map, mapInfo, tasks])

    useInvalidateMapSize(map)

    return (
        <MapRoot className="map-root">
            <LeafletTooltipStyles />
            <StyledMapContainer ref={setMap} attributionControl={false}>
                {mapInfo && <AuthTileLayer mapInfo={mapInfo} />}
                {mapInfo && !showLiveRobotPosition && recordedRobotMarker}
            </StyledMapContainer>
            <MapCompass />
            {showLiveRobotPosition && <LiveRobotMarker key={robot.id} map={map} robot={robot} />}
        </MapRoot>
    )
}

export function MissionDefinitionPlantMap({ plantCode, floorId, tasks }: MissionDefinitionPlantMapProps) {
    const [mapInfo, setMapInfo] = useState<PointillaMapInfo | undefined>(undefined)
    const [map, setMap] = useState<L.Map | null>(null)
    const backendApi = useBackendApi()
    const { installation } = useContext(InstallationContext)

    const loadMap = async () => {
        if (!map) return
        backendApi
            .getFloorMapInfo(installation.installationCode, plantCode, floorId)
            .then((info) => {
                setMapInfo(info)
                if (info) setMapOptions(map, info)
            })
            .catch((error) => {
                console.error('Error loading map:', error)
            })
    }

    useEffect(() => {
        loadMap()
    }, [plantCode, floorId, map])

    useEffect(() => {
        if (!tasks?.length || !map) return
        const taskMarkers = getTaskDefinitionMarkers(map, tasks)

        const group = L.featureGroup(taskMarkers)
        map.fitBounds(group.getBounds())

        return () => {
            taskMarkers.forEach((marker) => marker.remove())
        }
    }, [mapInfo])

    useInvalidateMapSize(map)

    return (
        <MapRoot className="map-root">
            <LeafletTooltipStyles />
            <StyledMapContainer ref={setMap} attributionControl={false}>
                {mapInfo && <AuthTileLayer mapInfo={mapInfo} />}
            </StyledMapContainer>
            <MapCompass />
        </MapRoot>
    )
}

export function InspectionsPlantMap({
    plantCode,
    floorId,
    inspections,
    onMarkerClick = () => {},
}: {
    plantCode: string
    floorId: string
    inspections: InspectionData[]
    onMarkerClick: (markerIndex: number) => void
}) {
    const { mapInfo, map, setMap } = useInspectionsPlantMapData(plantCode, floorId, inspections, onMarkerClick)
    useInvalidateMapSize(map)

    return (
        <MapRoot className="map-root">
            <LeafletTooltipStyles />
            <StyledMapContainer ref={setMap} attributionControl={false}>
                {mapInfo && <AuthTileLayer mapInfo={mapInfo} />}
            </StyledMapContainer>
        </MapRoot>
    )
}

export function useInspectionsPlantMapData(
    plantCode: string,
    floorId: string,
    inspections: InspectionData[],
    onMarkerClick: (markerIndex: number) => void
) {
    const [mapInfo, setMapInfo] = useState<PointillaMapInfo | undefined>(undefined)
    const [map, setMap] = useState<L.Map | null>(null)
    const backendApi = useBackendApi()
    const { installation } = useContext(InstallationContext)

    const inspectionWithPositions = inspections.filter(
        (i) => i.targetPosition !== null && i.targetPosition !== undefined
    )

    const loadMap = async () => {
        if (!map) return
        backendApi
            .getFloorMapInfo(installation.installationCode, plantCode, floorId)
            .then((info) => {
                setMapInfo(info)
                if (info) setMapOptions(map, info)
            })
            .catch((error) => {
                console.error('Error loading map:', error)
            })
    }

    useEffect(() => {
        loadMap()
    }, [plantCode, floorId, map])

    const positionsKey = JSON.stringify(inspectionWithPositions.map((i) => [i.targetPosition.x, i.targetPosition.y]))

    useEffect(() => {
        if (inspectionWithPositions.length <= 0 || !map || !mapInfo) return

        const taskMarkers = getInspectionMarkers(map, inspectionWithPositions)
        taskMarkers.forEach((t, i) => t.on('click', () => onMarkerClick(i)))

        return () => {
            taskMarkers.forEach((marker) => marker.remove())
        }
    }, [mapInfo, map, inspections])

    // Keyed on positions so refetched data with the same findings does not reset the user's pan and zoom
    useEffect(() => {
        if (inspectionWithPositions.length <= 0 || !map || !mapInfo) return
        const bounds = L.latLngBounds(inspectionWithPositions.map((i) => [i.targetPosition.y, i.targetPosition.x]))
        map.fitBounds(bounds)
    }, [mapInfo, map, positionsKey])

    return { mapInfo, map, setMap }
}

export function PlantPolygonMap({ inspectionArea, floorId }: PlantPolygonMapProps) {
    const [mapInfo, setMapInfo] = useState<PointillaMapInfo | undefined>(undefined)
    const [map, setMap] = useState<L.Map | null>(null)
    const backendApi = useBackendApi()
    const { installation } = useContext(InstallationContext)

    const { enabledRobots } = useAssetContext()
    const robotIdsInArea = enabledRobots.filter((r) => r.currentInspectionAreaId === inspectionArea.id).map((r) => r.id)
    const { robotIdAndPoses } = useAllRobotPosesTelemetry()

    const plantCode = inspectionArea.plantCode
    const polygon = inspectionArea.areaPolygon?.positions ?? []

    const loadMap = async () => {
        if (!map) return
        backendApi
            .getFloorMapInfo(installation.installationCode, plantCode, floorId)
            .then((info) => {
                setMapInfo(info)
                if (info) setMapOptions(map, info)
            })
            .catch((error) => {
                console.error('Error loading map:', error)
            })
    }

    const toLeafletPositions = (positions: PolygonPoint[]): [number, number][] => positions.map((p) => [p.y, p.x])

    const positions = polygon ? toLeafletPositions(polygon) : undefined

    const robotPoses = robotIdAndPoses
        .filter((idAndPose) => robotIdsInArea.includes(idAndPose.robotId))
        .map((idAndPose) => idAndPose.pose)
    useInvalidateMapSize(map)
    useRobotMarkers(map, robotPoses)

    useEffect(() => {
        loadMap()
    }, [plantCode, floorId, map])

    useEffect(() => {
        if (!positions || positions.length < 3 || !map) return
        const bounds = L.latLngBounds(positions)
        map.fitBounds(bounds)
    }, [inspectionArea, mapInfo])

    return (
        <MapRoot className="map-root">
            <LeafletTooltipStyles />
            <StyledMapContainer ref={setMap} attributionControl={false}>
                {polygon && positions && (
                    <Polygon
                        positions={positions}
                        pathOptions={{
                            color: 'blue',
                            fillOpacity: 0.2,
                            weight: 1,
                        }}
                    />
                )}
                {mapInfo && <AuthTileLayer mapInfo={mapInfo} />}
            </StyledMapContainer>
            <MapCompass />
        </MapRoot>
    )
}
