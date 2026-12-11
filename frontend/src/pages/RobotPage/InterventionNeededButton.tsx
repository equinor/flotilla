import { useLanguageContext } from 'contexts/LanguageContext'
import { RobotWithoutTelemetry } from 'models/Robot'
import { useAlertContext } from 'contexts/AlertContext'
import { StyledDialog } from 'components/Styles/StyledComponents'
import styled from 'styled-components'
import { useState, useContext } from 'react'
import { InstallationContext } from 'contexts/InstallationContext'
import { Button, Typography } from '@equinor/eds-core-react'
import { tokens } from '@equinor/eds-tokens'
import { useBackendApi } from 'api/UseBackendApi'

const StyledTextButton = styled(Button)`
    height: auto;
    min-height: ${tokens.shape.button.minHeight};
    text-align: left;
    align-self: stretch;
`

export const InterventionNeededButton = ({ robot }: { robot: RobotWithoutTelemetry }) => {
    const { TranslateText } = useLanguageContext()
    const { setBanner } = useAlertContext()
    const [isDisabled, setIsDisabled] = useState(false)
    const [isDialogOpen, setIsDialogOpen] = useState(false)
    const backendApi = useBackendApi()
    const { installation } = useContext(InstallationContext)

    const releaseInterventionNeeded = () => {
        disableButton()

        backendApi.releaseInterventionNeeded(installation.installationCode, robot.id).catch(() => {
            const errorMessage = TranslateText('Unable to release robot {0} from intervention mode', [robot.name ?? ''])
            setBanner(errorMessage, 'error')
        })
    }

    const disableButton = () => {
        setIsDisabled(true)
        setTimeout(() => {
            setIsDisabled(false)
        }, 1000)
    }

    const onConfirm = () => {
        releaseInterventionNeeded()
        setIsDialogOpen(false)
    }

    return (
        <>
            <StyledTextButton variant="outlined" disabled={isDisabled} onClick={() => setIsDialogOpen(true)}>
                {TranslateText('intervention_needed_button_text')}
            </StyledTextButton>
            <ReleaseInterventionNeededDialog
                isOpen={isDialogOpen}
                onClose={() => setIsDialogOpen(false)}
                onConfirm={onConfirm}
            />
        </>
    )
}

interface ReleaseInterventionNeededDialogProps {
    isOpen: boolean
    onClose: () => void
    onConfirm: () => void
}

const ReleaseInterventionNeededDialog = ({ isOpen, onClose, onConfirm }: ReleaseInterventionNeededDialogProps) => {
    const { TranslateText } = useLanguageContext()

    return (
        <StyledDialog open={isOpen}>
            <StyledDialog.CustomContent>
                <Typography variant="body_short">{TranslateText('intervention_needed_dialog_text')}</Typography>
            </StyledDialog.CustomContent>
            <StyledDialog.Actions>
                <Button color="danger" onClick={onConfirm}>
                    {TranslateText('confirm_word')}
                </Button>
                <Button onClick={onClose} variant="outlined">
                    {TranslateText('close_word')}
                </Button>
            </StyledDialog.Actions>
        </StyledDialog>
    )
}
