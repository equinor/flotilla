import { useLanguageContext } from 'contexts/LanguageContext'
import { RobotWithoutTelemetry } from 'models/Robot'
import { useAlertContext } from 'contexts/AlertContext'
import { Button } from '@equinor/eds-core-react'
import { tokens } from '@equinor/eds-tokens'
import styled from 'styled-components'
import { useState, useContext } from 'react'
import { InstallationContext } from 'contexts/InstallationContext'
import { useBackendApi } from 'api/UseBackendApi'

const StyledTextButton = styled(Button)`
    height: auto;
    min-height: ${tokens.shape.button.minHeight};
    text-align: left;
    align-self: stretch;
`

export const ReturnHomeButton = ({ robot }: { robot: RobotWithoutTelemetry }) => {
    const { TranslateText } = useLanguageContext()
    const { setBanner } = useAlertContext()
    const [isDisabled, setIsDisabled] = useState(false)
    const backendApi = useBackendApi()
    const { installation } = useContext(InstallationContext)

    const returnRobotToHome = () => {
        disableButton()

        backendApi.returnRobotToHome(installation.installationCode, robot.id).catch(() => {
            const errorMessage = TranslateText('Failed to send robot {0} home', [robot.name ?? ''])
            setBanner(errorMessage, 'error')
        })
    }

    const disableButton = () => {
        setIsDisabled(true)
        setTimeout(() => {
            setIsDisabled(false)
        }, 1000)
    }

    return (
        <StyledTextButton variant="outlined" disabled={isDisabled} onClick={returnRobotToHome}>
            {TranslateText('Return robot to home')}
        </StyledTextButton>
    )
}
