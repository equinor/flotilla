import L from 'leaflet'
import { afterEach, beforeEach, expect, test } from 'vitest'
import { addTaskMarkers, getRobotMarker } from 'pages/MissionPage/MapPosition/PointillaMapMarkers'
import { SensorType, Task, TaskStatus } from 'models/Task'

let container: HTMLDivElement
let map: L.Map

const task = (order: number, x: number, status = TaskStatus.NotStarted): Task => ({
    id: String(order),
    taskOrder: order,
    status,
    targetPosition: { x, y: 0, z: 0 },
    robotPose: {
        position: { x, y: 0, z: 0 },
        orientation: { x: 0, y: 0, z: 0, w: 1 },
    },
    sensorType: SensorType.Image,
    analysisTypes: [],
    isCompleted: false,
})

const groups = () => [...container.querySelectorAll<HTMLElement>('.task-marker-group')]
const numbers = (group: HTMLElement) =>
    [...group.querySelectorAll('.task-marker-number:not(button)')].map((element) => element.textContent)
const toggle = () => groups()[0].querySelector<HTMLButtonElement>('button')!

beforeEach(() => {
    container = document.createElement('div')
    Object.defineProperties(container, {
        clientWidth: { value: 400 },
        clientHeight: { value: 300 },
    })
    document.body.appendChild(container)
    Object.defineProperty(L.Browser, 'svg', { value: true })
    map = L.map(container, { crs: L.CRS.Simple, zoomAnimation: false }).setView([0, 0], 0)
})

afterEach(() => {
    map.remove()
    container.remove()
})

test('groups overlapping tasks transitively and separates them when zooming in', () => {
    const cleanup = addTaskMarkers(map, [task(1, 0), task(2, 20, TaskStatus.InProgress), task(3, 40), task(4, 150)])

    expect(groups()).toHaveLength(2)
    expect(numbers(groups()[0])).toEqual(['2', '1', '3'])

    map.setZoom(2, { animate: false })
    expect(groups()).toHaveLength(4)
    expect(groups().flatMap(numbers).sort()).toEqual(['1', '2', '3', '4'])

    cleanup()
    expect(groups()).toHaveLength(0)
    map.fire('moveend')
    expect(groups()).toHaveLength(0)
})

test('keeps tasks whose markers only touch at the edges separate', () => {
    addTaskMarkers(map, [task(1, 0), task(2, 28)])

    expect(groups()).toHaveLength(2)
})

test('groups a task that is hidden under the row of a nearby group', () => {
    addTaskMarkers(map, [...Array.from({ length: 6 }, (_, index) => task(index + 1, 0)), task(7, 100)])

    expect(groups()).toHaveLength(1)
    expect(numbers(groups()[0])).toEqual(['1', '2', '3', '4', '5', '6'])
    toggle().click()
    expect(numbers(groups()[0])).toContain('7')
})

test('expands and collapses large groups and keeps the expansion on redraw', () => {
    addTaskMarkers(
        map,
        Array.from({ length: 8 }, (_, index) => task(index + 1, 0))
    )

    expect(numbers(groups()[0])).toHaveLength(6)
    toggle().click()
    expect(numbers(groups()[0])).toHaveLength(8)

    map.fire('moveend')
    expect(numbers(groups()[0])).toHaveLength(8)

    toggle().click()
    expect(numbers(groups()[0])).toHaveLength(6)
})

test('keeps the leading marker in place while extending a group away from the map edge', () => {
    addTaskMarkers(map, [task(1, 190), task(2, 190), task(3, 190)])

    const icon = groups()[0].closest<HTMLElement>('.task-marker-icon')!
    expect(groups()[0].style.direction).toBe('rtl')
    expect(icon.style.marginLeft).toBe('-68px')
    expect(icon.style.marginTop).toBe('-16px')
})

test('draws the robot marker above the task markers', () => {
    addTaskMarkers(map, [task(1, 0)])
    const [, background] = getRobotMarker(map, task(1, 0).robotPose)

    expect(background.options.pane).toBe('robotBackground')
    expect(Number(map.getPane('robotBackground')?.style.zIndex)).toBeGreaterThan(
        Number(map.getPane('taskMarkers')?.style.zIndex)
    )
})
