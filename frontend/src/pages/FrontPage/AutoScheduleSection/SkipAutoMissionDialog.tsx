import { Button, Typography } from '@equinor/eds-core-react'
import { useState, useContext } from 'react'
import { InstallationContext } from 'contexts/InstallationContext'
import { useBackendApi } from 'api/UseBackendApi'
import { StyledDialog } from 'components/Styles/StyledComponents'
import { useAlertContext } from 'contexts/AlertContext'
import { useLanguageContext } from 'contexts/LanguageContext'
import { useMissionDefinitionsContext } from 'contexts/MissionDefinitionsContext'
import { useNow } from 'hooks/useNow'
import {
    AutoScheduleOccurrence,
    AutoScheduleOccurrenceStatus,
    canChangeOccurrenceSkip,
    formatScheduledAt,
} from 'models/AutoScheduleOccurrence'

export const SkipAutoMissionDialog = ({
    occurrence,
    onClose,
}: {
    occurrence: AutoScheduleOccurrence
    onClose: () => void
}) => {
    const api = useBackendApi()
    const { installation } = useContext(InstallationContext)
    const { TranslateText, language } = useLanguageContext()
    const { setBanner } = useAlertContext()
    const { autoScheduleOccurrences, autoScheduleError, refreshOccurrences } = useMissionDefinitionsContext()
    const [submitting, setSubmitting] = useState(false)
    const now = useNow()
    const undoSkip = occurrence.status === AutoScheduleOccurrenceStatus.Skipped
    const actionLabel = undoSkip ? 'Undo skip' : 'SkipAutoMission'
    const current = autoScheduleOccurrences.find(
        (item) => item.mission.id === occurrence.mission.id && item.scheduledAt === occurrence.scheduledAt
    )
    const eligible =
        !autoScheduleError &&
        current !== undefined &&
        current.status === occurrence.status &&
        current.skipId === occurrence.skipId &&
        (!undoSkip || occurrence.skipId !== null) &&
        canChangeOccurrenceSkip(current, now)

    const submit = async () => {
        setSubmitting(true)
        try {
            if (undoSkip) {
                if (!occurrence.skipId) throw new Error('Missing skip ID')
                await api.unskipAutoScheduledMission(
                    installation.installationCode,
                    occurrence.mission.id,
                    occurrence.skipId
                )
            } else
                await api.skipAutoScheduledMission(
                    installation.installationCode,
                    occurrence.mission.id,
                    occurrence.scheduledAt
                )
            onClose()
        } catch {
            setBanner(
                TranslateText(
                    undoSkip
                        ? 'Unable to undo this skip. Refresh the schedule and try again.'
                        : 'Unable to skip this occurrence. Refresh the schedule and try again.'
                ),
                'error'
            )
        } finally {
            setSubmitting(false)
            refreshOccurrences()
        }
    }

    return (
        <StyledDialog open onClose={submitting ? undefined : onClose}>
            <StyledDialog.Header>
                <StyledDialog.Title>{TranslateText(actionLabel)}</StyledDialog.Title>
            </StyledDialog.Header>
            <StyledDialog.CustomContent>
                <Typography>
                    {TranslateText(
                        undoSkip
                            ? 'Restore {0} scheduled for {1} (CET/CEST)? It will become eligible to run at that time.'
                            : 'Are you sure you want to skip {0} scheduled for {1} (CET/CEST)?',
                        [occurrence.mission.name, formatScheduledAt(occurrence.scheduledAt, language)]
                    )}
                </Typography>
                {!eligible && (
                    <Typography>
                        {TranslateText(
                            undoSkip
                                ? 'This skip can no longer be undone.'
                                : 'This occurrence can no longer be skipped.'
                        )}
                    </Typography>
                )}
            </StyledDialog.CustomContent>
            <StyledDialog.Actions>
                <Button onClick={onClose} disabled={submitting} variant="outlined">
                    {TranslateText('Cancel')}
                </Button>
                <Button
                    onClick={() => void submit()}
                    disabled={submitting || !eligible}
                    variant="outlined"
                    color={undoSkip ? 'primary' : 'danger'}
                >
                    {TranslateText(actionLabel)}
                </Button>
            </StyledDialog.Actions>
        </StyledDialog>
    )
}
