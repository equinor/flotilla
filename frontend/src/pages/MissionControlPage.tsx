import { InstallationContext } from 'contexts/InstallationContext'
import { Header } from 'components/Header/Header'
import { NavBar } from 'components/Header/NavBar'
import { useContext } from 'react'
import styled from 'styled-components'
import { useAssetContext } from 'contexts/AssetContext'
import { tokens } from '@equinor/eds-tokens'
import { useMissionsContext } from 'contexts/MissionRunsContext'
import { RobotWithoutTelemetry, RobotStatus } from 'models/Robot'
import { FrontPageSectionId } from 'models/FrontPageSectionId'
import { useState } from 'react'
import { NextAutoScheduleMissionView } from './FrontPage/AutoScheduleSection/NextAutoScheduleMissionView'
import {
    OngoingEmergencyMissionCard,
    OngoingMissionCard,
    OngoingMissionPlaceholderCard,
    OngoingReturnHomeMissionCard,
} from './FrontPage/MissionOverview/OngoingMissionCard'
import { RobotCard, RobotCardPlaceholder } from './FrontPage/MissionOverview/RobotCard'
import { RobotMissionQueueView } from './FrontPage/MissionOverview/MissionQueueView'
import { PageContent, PageBackground, cardShadow } from 'components/Styles/StyledComponents'
import { MissionStatus } from 'models/Mission'

const MissionControlCardStyle = styled.div`
    display: flex;
    gap: 0px;
    flex-direction: column;
    background: ${tokens.colors.ui.background__default.hex};
    border-left: 4px solid ${tokens.colors.interactive.primary__resting.hex};
    box-shadow: ${cardShadow};
`
const OngoingMissionControlCardStyle = styled.div`
    display: flex;
    align-items: flex-start;

    @media (max-width: 960px) {
        flex-direction: column;
    }
`

export const MissionControlPage = () => {
    const { installation } = useContext(InstallationContext)
    const { enabledRobots } = useAssetContext()

    const missionControlCards = enabledRobots.map((robot) => {
        return <MissionControlCard key={robot.id} robot={robot} />
    })

    return (
        <>
            <Header installation={installation} />
            <NavBar />
            <PageBackground>
                <PageContent>
                    {enabledRobots.length > 0 && missionControlCards}
                    {enabledRobots.length === 0 && <MissionControlPlaceholderCard />}
                    <NextAutoScheduleMissionView />
                </PageContent>
            </PageBackground>
        </>
    )
}

const MissionControlCard = ({ robot }: { robot: RobotWithoutTelemetry }) => {
    const { ongoingMissions } = useMissionsContext()
    const ongoingMission = ongoingMissions.find((mission) => mission.robot.id === robot.id)
    const [isOpen, setIsOpen] = useState<boolean>(true)

    let missionCard
    switch (robot.status) {
        case RobotStatus.ReturningHome:
            missionCard = (
                <OngoingReturnHomeMissionCard robot={robot} isOpen={isOpen} setIsOpen={setIsOpen} isPaused={false} />
            )
            break
        case RobotStatus.GoingToLockdown:
        case RobotStatus.GoingToRecharging:
            missionCard = <OngoingEmergencyMissionCard robot={robot} isOpen={isOpen} setIsOpen={setIsOpen} />
            break
        case RobotStatus.ReturnHomePaused:
            missionCard = (
                <OngoingReturnHomeMissionCard robot={robot} isOpen={isOpen} setIsOpen={setIsOpen} isPaused={true} />
            )
            break
        case RobotStatus.Paused:
        case RobotStatus.Busy:
            if (ongoingMission)
                missionCard = (
                    <OngoingMissionCard
                        mission={ongoingMission}
                        canBePaused={true}
                        canBeSkipped={true}
                        isOpen={isOpen}
                        setIsOpen={setIsOpen}
                    />
                )
            else missionCard = <OngoingMissionPlaceholderCard robot={robot} isOpen={isOpen} setIsOpen={setIsOpen} />
            break
        case RobotStatus.Stopping:
        case RobotStatus.Pausing:
        case RobotStatus.StoppingReturnHome:
            if (ongoingMission)
                missionCard = (
                    <OngoingMissionCard
                        mission={ongoingMission}
                        canBePaused={false}
                        canBeSkipped={false}
                        isOpen={isOpen}
                        setIsOpen={setIsOpen}
                    />
                )
            else missionCard = <OngoingMissionPlaceholderCard robot={robot} isOpen={isOpen} setIsOpen={setIsOpen} />
            break
        case RobotStatus.RechargingWithMission:
        case RobotStatus.GoingToRechargingWithMission:
            if (ongoingMission)
                missionCard = (
                    <OngoingMissionCard
                        mission={ongoingMission}
                        canBePaused={false}
                        canBeSkipped={true}
                        isOpen={isOpen}
                        setIsOpen={setIsOpen}
                        missionStatus={MissionStatus.PausedToCharge}
                    />
                )
            else missionCard = <OngoingMissionPlaceholderCard robot={robot} isOpen={isOpen} setIsOpen={setIsOpen} />
            break
        default:
            missionCard = <OngoingMissionPlaceholderCard robot={robot} isOpen={isOpen} setIsOpen={setIsOpen} />
            break
    }

    return (
        <MissionControlCardStyle id={FrontPageSectionId.RobotCard + robot.id} data-testid={`robot-card-${robot.id}`}>
            <OngoingMissionControlCardStyle>
                <RobotCard robot={robot} />
                {missionCard}
            </OngoingMissionControlCardStyle>
            {isOpen && <RobotMissionQueueView robot={robot} />}
        </MissionControlCardStyle>
    )
}

const MissionControlPlaceholderCard = () => {
    return (
        <MissionControlCardStyle>
            <OngoingMissionControlCardStyle>
                <RobotCardPlaceholder />
                <OngoingMissionPlaceholderCard />
            </OngoingMissionControlCardStyle>
        </MissionControlCardStyle>
    )
}
