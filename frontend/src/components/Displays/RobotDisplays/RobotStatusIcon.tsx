import { Icon, Typography } from '@equinor/eds-core-react'
import { RobotStatus } from 'models/Robot'
import { tokens } from '@equinor/eds-tokens'
import { useLanguageContext } from 'contexts/LanguageContext'
import { Icons } from 'utils/icons'
import { styled } from 'styled-components'

interface StatusProps {
    status?: RobotStatus
    itemSize?: 24 | 16 | 18 | 32 | 40 | 48 | undefined
}

const StyledStatus = styled.div`
    display: flex;
    flex-direction: row;
    align-items: center;
    gap: 2px;
`
const LongTypography = styled(Typography)<{ $fontSize?: 24 | 16 | 18 | 32 | 40 | 48 }>`
    font-size: ${(props) => props.$fontSize}px;
    overflow: visible;
    white-space: normal;
    text-overflow: unset;
    word-break: break-word;
    hyphens: auto;
`

export const RobotStatusChip = ({ status, itemSize }: StatusProps) => {
    const { TranslateText } = useLanguageContext()
    // Some statuses are displayed as another one below.
    let displayedStatus = status ?? RobotStatus.Offline

    let iconColor = tokens.colors.text.static_icons__default.hex
    let statusIcon: Icons
    switch (status) {
        case RobotStatus.Home:
        case RobotStatus.ReturningHome:
        case RobotStatus.Available: {
            statusIcon = Icons.Successful
            iconColor = tokens.colors.interactive.success__resting.hex
            break
        }
        case RobotStatus.Paused:
        case RobotStatus.ReturnHomePaused:
        case RobotStatus.Pausing:
        case RobotStatus.PausingReturnHome:
        case RobotStatus.Stopping:
        case RobotStatus.StoppingReturnHome:
        case RobotStatus.Busy: {
            statusIcon = Icons.Ongoing
            iconColor = tokens.colors.text.static_icons__default.hex
            break
        }
        case RobotStatus.GoingToRechargingWithMission:
        case RobotStatus.GoingToRecharging: {
            statusIcon = Icons.Ongoing
            iconColor = tokens.colors.text.static_icons__default.hex
            break
        }
        case RobotStatus.BlockedProtectiveStop: {
            statusIcon = Icons.Blocked
            iconColor = tokens.colors.interactive.danger__resting.hex
            break
        }
        case RobotStatus.UnknownStatus:
        case RobotStatus.Offline: {
            statusIcon = Icons.CloudOff
            iconColor = tokens.colors.text.static_icons__default.hex
            break
        }
        case RobotStatus.InterventionNeeded: {
            statusIcon = Icons.Blocked
            iconColor = tokens.colors.text.static_icons__default.hex
            break
        }
        case RobotStatus.RechargingWithMission:
        case RobotStatus.Recharging: {
            iconColor = '#FFC300'
            statusIcon = Icons.BatteryCharging
            displayedStatus = RobotStatus.Recharging
            break
        }
        case RobotStatus.Lockdown: {
            iconColor = tokens.colors.interactive.danger__resting.hex
            statusIcon = Icons.Warning
            displayedStatus = RobotStatus.Home
            break
        }
        case RobotStatus.GoingToLockdown: {
            iconColor = tokens.colors.interactive.danger__resting.hex
            statusIcon = Icons.Warning
            displayedStatus = RobotStatus.Busy
            break
        }
        case RobotStatus.Maintenance: {
            statusIcon = Icons.Warning
            break
        }

        default: {
            iconColor = tokens.colors.text.static_icons__default.hex
            statusIcon = Icons.CloudOff
            displayedStatus = RobotStatus.Offline
            break
        }
    }

    return (
        <StyledStatus data-testid="robot-status" data-status={status}>
            <Icon name={statusIcon} size={itemSize} style={{ color: iconColor }} />
            <LongTypography $fontSize={itemSize} variant="body_short">
                {TranslateText(displayedStatus)}
            </LongTypography>
        </StyledStatus>
    )
}
