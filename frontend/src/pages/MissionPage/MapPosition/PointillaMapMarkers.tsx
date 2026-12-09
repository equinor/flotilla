import { Task, TaskStatus } from 'models/Task'
import L from 'leaflet'
import robotPictogram from 'mediaAssets/onshore_drone.svg'
import { Pose } from 'models/Pose'
import { tokens } from '@equinor/eds-tokens'
import { MissionTaskDefinition } from 'models/MissionDefinition'
import { Position } from 'models/Position'
import { InspectionData } from 'models/InspectionRecord'

const robotIcon = L.icon({
    iconUrl: robotPictogram,
    iconSize: [20, 30],
    iconAnchor: [10, 15],
})

const taskMarkerPane = 'taskMarkers'
const robotBackgroundPane = 'robotBackground'

const taskMarkerSize = 32
const secondaryMarkerSlot = 26
const overlapTolerance = 4
const visibleTasksPerGroup = 6

const ensurePane = (map: L.Map, name: string, zIndex: number) => {
    if (!map.getPane(name)) map.createPane(name).style.zIndex = String(zIndex)
}

const getDrawRank = (task: Task) => {
    if (task.status === TaskStatus.InProgress || task.status === TaskStatus.Paused) return 2
    if (task.status === TaskStatus.NotStarted) return 1
    return 0
}

const orderTasksByPriority = (tasks: Task[]) =>
    [...tasks].sort((a, b) => getDrawRank(b) - getDrawRank(a) || a.taskOrder - b.taskOrder)

const getDisplayedCount = (taskCount: number, expanded: boolean) =>
    taskCount > visibleTasksPerGroup ? (expanded ? taskCount : visibleTasksPerGroup) + 1 : taskCount

const getGroupLayout = (map: L.Map, position: L.LatLngTuple, count: number) => {
    const size = map.getSize()
    const point = map.latLngToContainerPoint(position)
    const rightSpace = size.x - point.x + taskMarkerSize / 2
    const leftSpace = point.x + taskMarkerSize / 2
    const fullWidth = taskMarkerSize + (count - 1) * secondaryMarkerSlot
    const extendLeft = rightSpace < fullWidth && leftSpace > rightSpace
    const availableWidth = extendLeft ? leftSpace : rightSpace
    const columns = Math.min(
        count,
        Math.max(1, 1 + Math.floor((availableWidth - taskMarkerSize) / secondaryMarkerSlot))
    )
    const width = taskMarkerSize + (columns - 1) * secondaryMarkerSlot
    const top = point.y - taskMarkerSize / 2
    const height = Math.min(Math.ceil(count / columns) * taskMarkerSize, Math.max(taskMarkerSize, size.y - top))
    const anchorX = extendLeft ? width - taskMarkerSize / 2 : taskMarkerSize / 2
    const left = point.x - anchorX
    const footprint = L.bounds(
        [left + overlapTolerance, top + overlapTolerance],
        [left + width - overlapTolerance, top + height - overlapTolerance]
    )
    return { columns, width, height, anchorX, extendLeft, footprint }
}

const getGroupPosition = (group: Task[]): L.LatLngTuple => [group[0].targetPosition.y, group[0].targetPosition.x]

const getGroupFootprint = (map: L.Map, group: Task[]) =>
    getGroupLayout(map, getGroupPosition(group), getDisplayedCount(group.length, false)).footprint

const groupOverlappingTasks = (map: L.Map, tasks: Task[]) => {
    const groups = orderTasksByPriority(tasks).map((task) => [task])
    let merged = true

    while (merged) {
        merged = false
        const footprints = groups.map((group) => getGroupFootprint(map, group))

        for (let i = 0; i < groups.length; i++) {
            for (let j = groups.length - 1; j > i; j--) {
                if (footprints[i].overlaps(footprints[j])) {
                    groups[i].push(...groups.splice(j, 1)[0])
                    footprints.splice(j, 1)
                    merged = true
                }
            }
        }
    }
    return groups
}

const getGroupKey = (group: Task[]) => JSON.stringify(group.map((task) => task.id).sort())

const createGroupElement = (group: Task[], expanded: boolean, onToggle: () => void) => {
    const [lead, ...others] = group
    const ordered = [lead, ...others.sort((a, b) => a.taskOrder - b.taskOrder)]
    const hasMore = ordered.length > visibleTasksPerGroup
    const visible = expanded ? ordered : ordered.slice(0, visibleTasksPerGroup)

    const container = document.createElement('div')
    container.className = `task-marker-group${visible.length > 1 ? ' task-marker-group-multiple' : ''}`
    container.style.setProperty('--task-marker-foreground', tokens.colors.text.static_icons__default.hex)
    container.style.setProperty('--task-marker-background', tokens.colors.ui.background__default.hex)

    for (const [index, task] of visible.entries()) {
        const marker = document.createElement('span')
        marker.className = `task-marker-number${index === 0 ? ' task-marker-lead' : ''}`
        marker.textContent = String(task.taskOrder)
        container.appendChild(marker)
    }

    if (hasMore) {
        const toggle = document.createElement('button')
        toggle.type = 'button'
        toggle.className = 'task-marker-number task-marker-toggle'
        toggle.textContent = expanded ? '−' : '+'
        L.DomEvent.disableClickPropagation(toggle)
        toggle.addEventListener('click', onToggle)
        container.appendChild(toggle)
    }
    L.DomEvent.disableScrollPropagation(container)
    return container
}

const createGroupMarker = (map: L.Map, group: Task[], expanded: boolean, onToggle: () => void) => {
    const container = createGroupElement(group, expanded, onToggle)
    const position = getGroupPosition(group)
    const { columns, width, height, anchorX, extendLeft } = getGroupLayout(
        map,
        position,
        getDisplayedCount(group.length, expanded)
    )
    container.style.gridTemplateColumns = `${taskMarkerSize}px repeat(${columns - 1}, ${secondaryMarkerSlot}px)`
    container.style.direction = extendLeft ? 'rtl' : 'ltr'
    container.style.width = `${width}px`
    container.style.maxHeight = `${height}px`

    return L.marker(position, {
        pane: taskMarkerPane,
        keyboard: false,
        icon: L.divIcon({
            className: 'task-marker-icon',
            html: container,
            iconSize: [width, height],
            iconAnchor: [anchorX, taskMarkerSize / 2],
        }),
    }).addTo(map)
}

export const addTaskMarkers = (map: L.Map, tasks: Task[], expandedGroups = new Set<string>()) => {
    ensurePane(map, taskMarkerPane, 450)
    let markers: L.Marker[] = []

    const removeMarkers = () => {
        markers.forEach((marker) => marker.remove())
        markers = []
    }

    const drawMarkers = () => {
        removeMarkers()

        for (const group of groupOverlappingTasks(map, tasks)) {
            const key = getGroupKey(group)
            const toggleGroup = () => {
                if (expandedGroups.has(key)) expandedGroups.delete(key)
                else expandedGroups.add(key)
                drawMarkers()
            }
            markers.push(createGroupMarker(map, group, expandedGroups.has(key), toggleGroup))
        }
    }

    drawMarkers()
    map.on('moveend zoomend resize', drawMarkers)
    return () => {
        map.off('moveend zoomend resize', drawMarkers)
        removeMarkers()
    }
}

const getPositionMarker = (map: L.Map, pos: Position, index: number, warning?: boolean) => {
    const positionMarker = L.circleMarker([pos.y, pos.x], {
        radius: 15,
        fillColor: warning ? tokens.colors.ui.background__danger.hex : tokens.colors.ui.background__medium.hex,
        color: 'black',
        weight: 1,
        fillOpacity: 0.8,
    })
        .bindTooltip(index.toString(), {
            permanent: true,
            direction: 'center',
            className: 'circleLabel',
        })
        .addTo(map)
    return positionMarker
}

export const getTaskDefinitionMarkers = (map: L.Map, tasks: MissionTaskDefinition[]) => {
    return tasks.map((task, index) => getPositionMarker(map, task.targetPosition, index + 1))
}

export const getInspectionMarkers = (map: L.Map, inspections: InspectionData[]) =>
    inspections.map((inspection, index) =>
        getPositionMarker(
            map,
            inspection.targetPosition,
            index + 1,
            inspection.warning !== undefined && inspection.warning !== null
        )
    )

const getRobotAuraMarker = (map: L.Map, robotPose: Pose) => {
    const msFromMinToMax = 2000
    const minPixelRadius = 15
    const maxPixelRadius = 20
    const currentAuraRadius =
        ((new Date().getTime() % msFromMinToMax) * (maxPixelRadius - minPixelRadius)) / msFromMinToMax + minPixelRadius

    const auraMarker = L.circleMarker([robotPose.position.y, robotPose.position.x], {
        pane: robotBackgroundPane,
        radius: currentAuraRadius,
        fillColor: tokens.colors.interactive.primary__resting.hex,
        weight: 0,
        fillOpacity: 0.6,
    }).addTo(map)

    return auraMarker
}

export const getRobotMarker = (map: L.Map, robotPose: Pose) => {
    ensurePane(map, robotBackgroundPane, 500)
    const auraMarker = getRobotAuraMarker(map, robotPose)
    const backgroundMarker = L.circleMarker([robotPose.position.y, robotPose.position.x], {
        pane: robotBackgroundPane,
        radius: 15,
        fillColor: tokens.colors.ui.background__default.hex,
        color: 'black',
        weight: 1,
        fillOpacity: 1,
    }).addTo(map)
    const robotMarker = L.marker([robotPose.position.y, robotPose.position.x], {
        icon: robotIcon,
    }).addTo(map)

    return [auraMarker, backgroundMarker, robotMarker]
}
