import { act } from 'react'
import { createRoot, Root } from 'react-dom/client'
import { MemoryRouter } from 'react-router'
import { Table } from '@equinor/eds-core-react'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { Mission, MissionStatus } from 'models/Mission'
import { HistoricMissionCard, SimpleHistoricMissionCard } from 'pages/MissionHistory/HistoricMissionCard'

vi.mock('contexts/InstallationContext', async () => {
    const { createContext } = await import('react')
    return { InstallationContext: createContext({ installation: { installationCode: 'test' } }) }
})
vi.mock('components/Displays/MissionButtons/MissionRestartButton', () => ({
    MissionRestartButton: () => null,
}))

let container: HTMLDivElement
let root: Root

beforeEach(() => {
    vi.stubGlobal('IS_REACT_ACT_ENVIRONMENT', true)
    container = document.createElement('div')
    document.body.appendChild(container)
    root = createRoot(container)
})

afterEach(() => {
    act(() => root.unmount())
    container.remove()
    vi.unstubAllGlobals()
})

const mission = {
    id: 'mission-1',
    name: 'Oil inspection',
    status: MissionStatus.Successful,
    robot: { name: 'Robot 1' },
    tasks: [],
} as unknown as Mission

const renderCard = (card: React.ReactNode) => {
    act(() => {
        root.render(
            <MemoryRouter>
                <Table>
                    <Table.Body>{card}</Table.Body>
                </Table>
            </MemoryRouter>
        )
    })
    return container.querySelector('a')
}

test('mission history name is a real link to the mission page', () => {
    const link = renderCard(<HistoricMissionCard mission={mission} />)

    expect(link?.textContent).toBe('Oil inspection')
    expect(link?.getAttribute('href')).toBe('/test/mission/mission-1')
})

test('simple mission history name is a real link to the simple mission page', () => {
    const link = renderCard(<SimpleHistoricMissionCard mission={mission} />)

    expect(link?.textContent).toBe('Oil inspection')
    expect(link?.getAttribute('href')).toBe('/test/mission-simple?id=mission-1')
})
