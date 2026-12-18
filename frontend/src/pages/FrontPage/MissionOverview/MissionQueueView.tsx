import styled from 'styled-components'
import { MissionQueueCard } from './MissionQueueCard'
import { Mission } from 'models/Mission'
import { useLanguageContext } from 'contexts/LanguageContext'
import { useAlertContext } from 'contexts/AlertContext'
import { RobotWithoutTelemetry } from 'models/Robot'
import { tokens } from '@equinor/eds-tokens'
import { useState } from 'react'
import { Button, Dialog, Typography } from '@equinor/eds-core-react'
import { StyledDialog } from 'components/Styles/StyledComponents'
import { useBackendApi } from 'api/UseBackendApi'
import { useRobotTelemetry } from 'hooks/useRobotTelemetry'

const StyledMissionView = styled.div`
    display: flex;
    padding: 16px;
    flex-direction: column;
    gap: 8px;
    align-self: stretch;
    border-top: 1px solid ${tokens.colors.ui.background__medium.hex};
`
const StyledTitleAndButton = styled.div`
    display: flex;
    flex-directon: row;
    justify-content: space-between;
    align-items: center;
`

const StyledWrapper = styled.div`
    display: flex;
    gap: 8px;
`

export const RobotMissionQueueView = ({ robot }: { robot: RobotWithoutTelemetry }) => {
    const { TranslateText } = useLanguageContext()
    const { robotQueue } = useRobotTelemetry(robot)
    const { setBanner } = useAlertContext()
    const [isdialogOpen, setIsDialogOpen] = useState(false)

    const backendApi = useBackendApi()

    const onDeleteMission = (mission: Mission) =>
        backendApi.unscheduleMission(mission.id).catch(() => {
            const errorMessage = TranslateText('Failed to unschedule mission from queue')
            setBanner(errorMessage, 'error')
        })

    const onDeleteAllMissions = () =>
        backendApi.unscheduleAllMissions(robot.id).catch(() => {
            const errorMessage = TranslateText('Failed to unschedule all missions from robot queue')
            setBanner(errorMessage, 'error')
        })

    const handleButton = () => {
        onDeleteAllMissions()
        setIsDialogOpen(false)
    }

    const missionQueueDisplay = robotQueue.map((mission, index) => (
        <MissionQueueCard key={mission.id} order={index + 1} mission={mission} onDeleteMission={onDeleteMission} />
    ))

    return (
        <>
            {robotQueue.length > 0 && (
                <StyledMissionView>
                    <StyledTitleAndButton>
                        <Typography variant="h5">{TranslateText('Queued Missions')}</Typography>
                        <Button variant="ghost" aria-haspopup="dialog" onClick={() => setIsDialogOpen(true)}>
                            <Typography variant="caption">{TranslateText('Remove all')}</Typography>
                        </Button>
                        <StyledDialog open={isdialogOpen} onClose={() => setIsDialogOpen(false)} isDismissable={true}>
                            <Dialog.Header>
                                <Dialog.Title>
                                    <Typography variant="h3">{TranslateText('Remove all missions')}</Typography>
                                </Dialog.Title>
                            </Dialog.Header>
                            <Dialog.CustomContent>
                                <Typography variant="body_short">
                                    {TranslateText('Remove all missions dialog text')}
                                </Typography>
                            </Dialog.CustomContent>
                            <Dialog.Actions>
                                <StyledWrapper>
                                    <Button variant="outlined" onClick={() => setIsDialogOpen(false)}>
                                        {TranslateText('Cancel')}
                                    </Button>
                                    <Button onClick={handleButton}>{TranslateText('Remove all missions')}</Button>
                                </StyledWrapper>
                            </Dialog.Actions>
                        </StyledDialog>
                    </StyledTitleAndButton>
                    {missionQueueDisplay}
                </StyledMissionView>
            )}
        </>
    )
}
