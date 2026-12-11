import { Button, Dialog, List, Typography } from '@equinor/eds-core-react'
import { StyledDialog, VerticalContent } from './ScheduleMissionStyles'
import { useLanguageContext } from 'contexts/LanguageContext'
import { useEffect, useState, useContext } from 'react'
import { InstallationContext } from 'contexts/InstallationContext'
import { useBackendApi } from 'api/UseBackendApi'

interface ConflictingRobotInspectionAreaDialogProps {
    closeDialog: () => void
    robotInspectionAreaId: string
    desiredInspectionAreaName: string
}

interface ConflictingMissionInspectionAreasDialogProps {
    closeDialog: () => void
    missionInspectionAreaNames: string[]
}

export const ConflictingRobotInspectionAreaDialog = ({
    closeDialog,
    robotInspectionAreaId,
    desiredInspectionAreaName,
}: ConflictingRobotInspectionAreaDialogProps) => {
    const { TranslateText } = useLanguageContext()
    const [robotInspectionAreaName, setRobotInspectionAreaName] = useState<string>('...')
    const backendApi = useBackendApi()
    const { installation } = useContext(InstallationContext)

    useEffect(() => {
        backendApi
            .getInspectionAreaById(installation.installationCode, robotInspectionAreaId)
            .then((inspectionArea) => {
                if (inspectionArea) {
                    setRobotInspectionAreaName(inspectionArea.inspectionAreaName)
                }
            })
            .catch((error) => {
                console.error('Error fetching inspection area:', error)
                setRobotInspectionAreaName('Unknown Inspection Area')
            })
    }, [robotInspectionAreaId, backendApi, installation.installationCode])

    return (
        <StyledDialog open={true} onClose={closeDialog}>
            <Dialog.Header>
                <Typography variant="h5">{TranslateText('Conflicting inspection areas')}</Typography>
            </Dialog.Header>
            <Dialog.Content>
                <VerticalContent>
                    <Typography>
                        {TranslateText('The missions you are trying to add are on')} <b>{desiredInspectionAreaName}</b>{' '}
                        {TranslateText('but the robot is currently running missions on')}{' '}
                        {<b>{robotInspectionAreaName}</b>}.
                    </Typography>
                    <Typography>{TranslateText('Will not be added dialog text')}</Typography>
                </VerticalContent>
            </Dialog.Content>
            <Dialog.Actions>
                <Button variant="outlined" color="danger" onClick={closeDialog}>
                    {TranslateText('Close')}
                </Button>
            </Dialog.Actions>
        </StyledDialog>
    )
}

export const ConflictingMissionInspectionAreasDialog = ({
    closeDialog,
    missionInspectionAreaNames,
}: ConflictingMissionInspectionAreasDialogProps) => {
    const { TranslateText } = useLanguageContext()

    const MissionInspectionAreaNamesList = (
        <List>
            {missionInspectionAreaNames.map((inspectionAreaName) => (
                <List.Item key={inspectionAreaName}>
                    <b>{inspectionAreaName}</b>
                </List.Item>
            ))}
        </List>
    )

    return (
        <StyledDialog open={true} onClose={closeDialog}>
            <Dialog.Header>
                <Typography variant="h5">{TranslateText('Conflicting inspection areas')}</Typography>
            </Dialog.Header>
            <Dialog.Content>
                <VerticalContent>
                    <Typography>
                        {TranslateText('The missions you are trying to add are on these inspection areas:')}
                        {MissionInspectionAreaNamesList}
                    </Typography>
                    <Typography>{TranslateText('You can only add missions from one inspection area.')}</Typography>
                </VerticalContent>
            </Dialog.Content>
            <Dialog.Actions>
                <Button variant="outlined" color="danger" onClick={closeDialog}>
                    {TranslateText('Close')}
                </Button>
            </Dialog.Actions>
        </StyledDialog>
    )
}
