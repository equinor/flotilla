import { Table, Typography, Icon, Button } from '@equinor/eds-core-react'
import styled from 'styled-components'
import { useLanguageContext } from 'contexts/LanguageContext'
import { InspectionArea } from 'models/InspectionArea'
import { tokens } from '@equinor/eds-tokens'
import { AnalysisType, MissionDefinition } from 'models/MissionDefinition'
import { useNavigate } from 'react-router'
import { Icons } from 'utils/icons'
import { compareMissionDefinitions } from './InspectionUtilities'
import { formatDateTime } from 'utils/StringFormatting'
import { useContext } from 'react'
import { useAssetContext } from 'contexts/AssetContext'
import { FrontPageSectionId } from 'models/FrontPageSectionId'
import { SmallScreenInfoText } from 'utils/InfoText'
import { phone_width } from 'utils/constants'
import { InstallationContext } from 'contexts/InstallationContext'
import { StyledTableCell, StyledTableRow } from 'components/Styles/StyledComponents'
import { useMissionsContext } from 'contexts/MissionRunsContext'
import { useAllRobotQueues } from 'hooks/useRobotTelemetry'
import { Mission } from 'models/Mission'

const StyledIcon = styled(Icon)`
    display: flex;
    justify-content: center;
    height: 1.3rem;
    width: 1.3rem;
`
const TableTitle = styled.p`
    margin: 0 0 0.875rem 0;
    font-family: Equinor, sans-serif;
    font-size: 0.92rem;
    font-weight: 600;
    letter-spacing: 0.08em;
    text-transform: uppercase;
    color: ${tokens.colors.text.static_icons__default.hex};
`
const StyledTable = styled.div`
    display: grid;
    overflow-x: auto;
    @media (max-width: ${phone_width}) {
        width: 100%;
    }
    max-width: fit-content;
`
const Centered = styled.div`
    display: flex;
    justify-content: center;
`
const StyledContent = styled.div`
    display: grid;
    grid-template-columns: 14px auto;
    align-items: center;
    gap: 4px;
    color: ${tokens.colors.text.static_icons__secondary.hex};
`

enum Columns {
    Name = 'Name',
    Description = 'Description',
    AnalysisType = 'Analysis type',
    Status = 'Status',
    LastCompleted = 'LastCompleted',
    AddToQueue = 'AddToQueue',
}

const analysisTypeLabels: Record<AnalysisType, string> = {
    [AnalysisType.CLOE]: 'Constant level oiler',
    [AnalysisType.Fencilla]: 'Perimeter breach detection',
    [AnalysisType.ThermalReading]: 'Thermal reading',
    [AnalysisType.CO2]: 'CO2Measurement',
    [AnalysisType.AcousticMeasurement]: 'Acoustic leak detection',
}

const HideColumnsOnSmallScreen = styled.div`
    #SmallScreenInfoText {
        display: none;
    }
    @media (max-width: ${phone_width}) {
        #${Columns.Description} {
            display: none;
        }
        #${Columns.Status} {
            display: none;
        }
        #${Columns.LastCompleted} {
            display: none;
        }
        #SmallScreenInfoText {
            display: grid;
            grid-template-columns: auto auto;
            gap: 0.3em;
            align-items: center;
            padding-bottom: 1rem;
        }
    }
`

interface IMissionRowProps {
    mission: MissionDefinition
    setMissions: (selectedMissions: MissionDefinition[]) => void
    queuedMissions: Mission[]
    scheduleButtonDisabled: boolean
}

const MissionRow = ({ mission, setMissions, queuedMissions, scheduleButtonDisabled }: IMissionRowProps) => {
    const { TranslateText } = useLanguageContext()
    const { ongoingMissions } = useMissionsContext()
    const { installation } = useContext(InstallationContext)
    const navigate = useNavigate()

    const isScheduled = queuedMissions.map((m) => m.missionId).includes(mission.id)
    const isOngoing = ongoingMissions.map((m) => m.missionId).includes(mission.id)

    let status = <></>
    if (isOngoing) {
        status = (
            <StyledContent>
                <Icon name={Icons.Ongoing} size={16} />
                {TranslateText('InProgress')}
            </StyledContent>
        )
    } else if (isScheduled) {
        status = (
            <StyledContent>
                <Icon name={Icons.Queued} size={16} />
                {TranslateText('Queued')}
            </StyledContent>
        )
    }

    const lastCompleted = mission.lastSuccessfulRun?.endTime
        ? formatDateTime(mission.lastSuccessfulRun.endTime)
        : TranslateText('Never')
    const analysisTypes = [...new Set(mission.tasks.flatMap((task) => task.analysisTypes))]
    const analyses = analysisTypes.length
        ? analysisTypes.map((type) => TranslateText(analysisTypeLabels[type] ?? type)).join(', ')
        : TranslateText('None')

    return (
        <StyledTableRow key={mission.id}>
            <Table.Cell id={Columns.Name}>
                <Typography
                    link
                    onClick={() => navigate(`/${installation.installationCode}/missiondefinition/${mission.id}`)}
                >
                    {mission.name}
                </Typography>
            </Table.Cell>
            <Table.Cell id={Columns.Description} style={{ wordBreak: 'break-word' }}>
                {mission.comment}
            </Table.Cell>
            <Table.Cell id={Columns.AnalysisType}>{analyses}</Table.Cell>
            <Table.Cell id={Columns.Status}>{status}</Table.Cell>
            <Table.Cell id={Columns.LastCompleted}>{lastCompleted}</Table.Cell>
            <Table.Cell id={Columns.AddToQueue}>
                <Centered>
                    <Button
                        style={{ width: scheduleButtonDisabled ? '110px' : '' }}
                        variant="ghost_icon"
                        data-testid={`schedule-mission-${mission.id}`}
                        disabled={scheduleButtonDisabled}
                        onClick={() => {
                            setMissions([mission])
                        }}
                    >
                        <StyledIcon color={`${tokens.colors.interactive.focus.hex}`} name={Icons.Add} size={24} />
                        {scheduleButtonDisabled && <>{TranslateText('No robot available')}</>}
                    </Button>
                </Centered>
            </Table.Cell>
        </StyledTableRow>
    )
}

interface IProps {
    inspectionArea: InspectionArea
    missionDefinitions: MissionDefinition[]
    setSelectedMissions: (selectedMissions: MissionDefinition[]) => void
}

export const MissionSchedulingTable = ({ inspectionArea, missionDefinitions, setSelectedMissions }: IProps) => {
    const { TranslateText } = useLanguageContext()
    const { enabledRobots } = useAssetContext()
    const allRobotQueues = useAllRobotQueues(enabledRobots)

    return (
        <StyledTable id={FrontPageSectionId.InspectionTable}>
            <HideColumnsOnSmallScreen>
                <Table>
                    <Table.Caption>
                        <TableTitle>{inspectionArea.inspectionAreaName}</TableTitle>
                        <SmallScreenInfoText />
                    </Table.Caption>
                    <Table.Head sticky>
                        <Table.Row>
                            {Object.values(Columns).map((col) => (
                                <StyledTableCell id={col} key={col}>
                                    {TranslateText(col)}
                                </StyledTableCell>
                            ))}
                        </Table.Row>
                    </Table.Head>
                    <Table.Body style={{ backgroundColor: tokens.colors.ui.background__default.hex }}>
                        {missionDefinitions.sort(compareMissionDefinitions).map((mission) => (
                            <MissionRow
                                key={mission.id}
                                mission={mission}
                                setMissions={setSelectedMissions}
                                queuedMissions={allRobotQueues}
                                scheduleButtonDisabled={enabledRobots.length === 0}
                            />
                        ))}
                    </Table.Body>
                </Table>
            </HideColumnsOnSmallScreen>
        </StyledTable>
    )
}
