import { useContext, useState } from 'react'
import { useNavigate } from 'react-router'
import { MissionDefinitionHeader } from './MissionDefinitionHeader/MissionDefinitionHeader'
import { Header } from 'components/Header/Header'
import { MissionDefinition } from 'models/MissionDefinition'
import { Button, Typography, Icon } from '@equinor/eds-core-react'
import { useLanguageContext } from 'contexts/LanguageContext'
import { MissionDefinitionUpdateForm } from 'models/MissionDefinitionUpdateForm'
import { Icons } from 'utils/icons'
import { tokens } from '@equinor/eds-tokens'
import { useMissionDefinitionsContext } from 'contexts/MissionDefinitionsContext'
import { PageContent, PageBackground, subtleCardShadow } from 'components/Styles/StyledComponents'
import styled from 'styled-components'
import { useAlertContext } from 'contexts/AlertContext'
import { MissionDefinitionTaskTableAndMap } from '../MissionPage/TaskTableAndMap'
import { EditButton, FormContainer, FormItem, TitleComponent } from './MissionDefinitionStyledComponents'
import {
    MissionCommentEditDialog,
    MissionNameEditDialog,
    MissionSchedulingEditDialog,
} from 'components/Dialogs/MissionEditDialog'
import { formulateAutoScheduleFrequencyAsString } from 'utils/language'
import { useBackendApi } from 'api/UseBackendApi'
import { InstallationContext } from 'contexts/InstallationContext'
import { phone_width } from 'utils/constants'

const StyledCard = styled.div`
    display: flex;
    flex-direction: column;
    gap: 8px;
    padding: 16px;
    min-height: 100px;
    height: auto;
    background: ${tokens.colors.ui.background__default.hex};
    box-shadow: ${subtleCardShadow};
    overflow-y: hidden;
`
const StyledTableAndMap = styled.div`
    overflow-x: auto;
`

const StyledTopComponents = styled.div`
    display: flex;
    justify-content: flex-start;
    gap: 30px;
    @media (max-width: ${phone_width}) {
        flex-direction: column;
    }
`
const StyledButton = styled(Button)`
    width: 160px;
    @media (max-width: ${phone_width}) {
        width: 100%;
    }
`
const StyledFieldTitle = styled.span`
    font-family: Equinor, sans-serif;
    font-size: 0.75rem;
    font-weight: 600;
    letter-spacing: 0.1em;
    text-transform: uppercase;
    color: ${tokens.colors.text.static_icons__default.hex};
`

const StyledMissionDefinitionPageBody = styled.div`
    display: flex;
    flex-direction: column;
    gap: 30px;
`

const MetadataItem = ({
    title,
    content,
    onEdit,
    onDelete,
}: {
    title: string
    content: any
    onEdit?: () => void
    onDelete?: () => void
}) => {
    return (
        <FormItem>
            <StyledCard>
                <TitleComponent>
                    <StyledFieldTitle>{title}</StyledFieldTitle>
                    {onEdit && (
                        <EditButton variant="ghost" onClick={onEdit}>
                            <Icon name={Icons.Edit} size={16} />
                        </EditButton>
                    )}
                    {onDelete && (
                        <EditButton variant="ghost" onClick={onDelete}>
                            <Icon name={Icons.Delete} size={16} />
                        </EditButton>
                    )}
                </TitleComponent>
                <Typography
                    variant="body_long"
                    group="paragraph"
                    color={tokens.colors.text.static_icons__secondary.hex}
                >
                    {content}
                </Typography>
            </StyledCard>
        </FormItem>
    )
}

const MissionDefinitionPageBody = ({ missionDefinition }: { missionDefinition: MissionDefinition }) => {
    const { TranslateText } = useLanguageContext()
    const { setBanner } = useAlertContext()
    const backendApi = useBackendApi()
    const { installation } = useContext(InstallationContext)

    const [isEditingName, setIsEditingName] = useState<boolean>(false)
    const [isEditingComment, setIsEditingComment] = useState<boolean>(false)
    const [isEditingSchedule, setIsEditingSchedule] = useState<boolean>(false)

    const onDeleteAutoSchedule = () => {
        const defaultMissionDefinitionForm: MissionDefinitionUpdateForm = {
            comment: missionDefinition.comment,
            schedulingTimesCETperWeek: [],
            name: missionDefinition.name,
        }
        backendApi
            .updateMissionDefinition(installation.installationCode, missionDefinition.id, defaultMissionDefinitionForm)
            .catch(() => {
                const errorMessage = TranslateText('Failed to delete auto schedule frequency')
                setBanner(errorMessage, 'error')
            })
    }

    return (
        <StyledMissionDefinitionPageBody>
            <FormContainer>
                <MetadataItem
                    title={TranslateText('Name')}
                    content={missionDefinition.name}
                    onEdit={() => setIsEditingName(true)}
                />
                <MetadataItem
                    title={TranslateText('Inspection area')}
                    content={missionDefinition.inspectionArea.inspectionAreaName}
                />
                <MetadataItem
                    title={TranslateText('Automated scheduling')}
                    content={formulateAutoScheduleFrequencyAsString(
                        missionDefinition.autoScheduleFrequency,
                        TranslateText
                    )}
                    onEdit={() => setIsEditingSchedule(true)}
                    onDelete={onDeleteAutoSchedule}
                />
                <MetadataItem
                    title={TranslateText('Comment')}
                    content={missionDefinition.comment}
                    onEdit={() => setIsEditingComment(true)}
                />
            </FormContainer>

            {isEditingName && (
                <MissionNameEditDialog
                    mission={missionDefinition}
                    isOpen={isEditingName}
                    onClose={() => setIsEditingName(false)}
                />
            )}

            {isEditingComment && (
                <MissionCommentEditDialog
                    mission={missionDefinition}
                    isOpen={isEditingComment}
                    onClose={() => setIsEditingComment(false)}
                />
            )}

            {isEditingSchedule && (
                <MissionSchedulingEditDialog
                    mission={missionDefinition}
                    isOpen={isEditingSchedule}
                    onClose={() => setIsEditingSchedule(false)}
                />
            )}

            {missionDefinition.robotMissionId ? (
                <MetadataItem
                    title={TranslateText('Robot-stored mission')}
                    content={missionDefinition.robotMissionId}
                />
            ) : (
                <StyledTableAndMap>
                    <MissionDefinitionTaskTableAndMap missionDefinition={missionDefinition} />
                </StyledTableAndMap>
            )}
        </StyledMissionDefinitionPageBody>
    )
}

export const MissionDefinitionPage = ({ missionId }: { missionId: string }) => {
    const { missionDefinitions } = useMissionDefinitionsContext()
    const { installation } = useContext(InstallationContext)
    const { TranslateText } = useLanguageContext()
    const navigate = useNavigate()

    const selectedMissionDefinition = missionDefinitions.find((m) => m.id === missionId)

    return (
        <>
            <Header installation={installation} />
            {selectedMissionDefinition !== undefined && (
                <PageBackground>
                    <PageContent>
                        <StyledTopComponents>
                            <MissionDefinitionHeader missionDefinition={selectedMissionDefinition} />
                            <StyledButton
                                variant="outlined"
                                disabled={!selectedMissionDefinition.lastSuccessfulRun}
                                onClick={() =>
                                    navigate(
                                        `/${installation.installationCode}/mission/${selectedMissionDefinition.lastSuccessfulRun!.id}`
                                    )
                                }
                            >
                                {TranslateText('View last run') +
                                    (selectedMissionDefinition.lastSuccessfulRun
                                        ? ''
                                        : ': ' + TranslateText('Not yet performed'))}
                            </StyledButton>
                        </StyledTopComponents>
                        <MissionDefinitionPageBody missionDefinition={selectedMissionDefinition} />
                    </PageContent>
                </PageBackground>
            )}
        </>
    )
}
