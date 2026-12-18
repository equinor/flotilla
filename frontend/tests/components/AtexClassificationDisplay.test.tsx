import { act } from 'react'
import { createRoot, Root } from 'react-dom/client'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { AtexClassificationDisplay } from 'components/Displays/RobotDisplays/AtexClassificationDisplay'
import { RobotStatus, RobotType, RobotWithoutTelemetry, robotAtexClassification } from 'models/Robot'
import { DashboardRobotInfo } from 'pages/DashboardPage/DashboardRobotInfo'
import { LanguageProvider } from 'contexts/LanguageContext'
import { Installation } from 'models/Installation'

vi.mock('hooks/useRobotTelemetry', () => ({
    useRobotTelemetry: () => ({ robotPressureLevel: 0.2, robotBatteryLevel: 82 }),
}))

let container: HTMLDivElement
let root: Root

beforeEach(() => {
    Object.assign(globalThis, { IS_REACT_ACT_ENVIRONMENT: true })
    window.localStorage.setItem('flotilla-language', 'en')
    container = document.createElement('div')
    document.body.appendChild(container)
    root = createRoot(container)
})

afterEach(() => {
    act(() => root.unmount())
    container.remove()
    window.localStorage.removeItem('flotilla-language')
})

test.each([
    [RobotType.TaurobInspector, 'EX'],
    [RobotType.TaurobOperator, 'EX'],
    [RobotType.AnymalD, 'Non-EX'],
    [RobotType.Robot, 'Non-EX'],
    [RobotType.AnymalX, null],
    [RobotType.Turtlebot, null],
    [RobotType.NoneType, null],
] as const)('renders the confirmed classification for %s, hiding unknowns', (type, label) => {
    act(() =>
        root.render(
            <LanguageProvider>
                <AtexClassificationDisplay classification={robotAtexClassification[type]} />
            </LanguageProvider>
        )
    )
    expect(container.querySelector('[role="status"]')?.textContent ?? null).toBe(label)
    if (label) expect(container.textContent).toContain('EX classification')
})

test.each([
    [RobotType.TaurobInspector, 'EX'],
    [RobotType.AnymalD, 'Ikke EX'],
] as const)('renders the Norwegian EX classification for %s', (type, label) => {
    window.localStorage.setItem('flotilla-language', 'no')
    act(() =>
        root.render(
            <LanguageProvider>
                <AtexClassificationDisplay classification={robotAtexClassification[type]} />
            </LanguageProvider>
        )
    )
    expect(container.querySelector('[role="status"]')?.textContent).toBe(label)
    expect(container.textContent).toContain('EX-klassifisering')
})

const placeholderInstallation: Installation = {
    id: 'placeholderInstallationId',
    name: 'placeholderInstallationName',
    installationCode: 'placeholderInstallationCode',
    relevantDataViews: [],
}

const placeholderRobot: RobotWithoutTelemetry = {
    id: 'placeholderRobotId',
    currentInstallation: placeholderInstallation,
    status: RobotStatus.Busy,
    deprecated: false,
    type: RobotType.Robot,
}

test('shows Taurob pressure separately and keeps only the classification when offline', () => {
    const robot = { ...placeholderRobot, type: RobotType.TaurobInspector }
    act(() =>
        root.render(
            <LanguageProvider>
                <DashboardRobotInfo robot={robot} />
            </LanguageProvider>
        )
    )
    expect(container.textContent).toContain('Pressure200mBar')
    expect(container.querySelector('[role="status"]')?.textContent).toBe('EX')
    act(() =>
        root.render(
            <LanguageProvider>
                <DashboardRobotInfo robot={{ ...robot, status: RobotStatus.Offline }} />
            </LanguageProvider>
        )
    )
    expect(container.textContent).not.toContain('mBar')
    expect(container.querySelector('[role="status"]')?.textContent).toBe('EX')
})
