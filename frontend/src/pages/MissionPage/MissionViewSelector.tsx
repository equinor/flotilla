import { Button, Typography } from '@equinor/eds-core-react'
import { useLanguageContext } from 'contexts/LanguageContext'
import styled from 'styled-components'

export type MissionView = 'live' | 'historic'

const ViewOptions = styled.div`
    display: flex;
    flex-wrap: wrap;
    gap: 4px;
`

const viewLabels = { live: 'Live view', historic: 'Historic view' } as const
const missionViews: MissionView[] = ['live', 'historic']

export const MissionViewSelector = ({
    activeView,
    canViewHistory,
    onSelectView,
}: {
    activeView: MissionView
    canViewHistory: boolean
    onSelectView: (view: MissionView) => void
}) => {
    const { TranslateText } = useLanguageContext()

    if (!canViewHistory) return <Typography variant="h5">{TranslateText(viewLabels.live)}</Typography>

    return (
        <ViewOptions role="group" aria-label={TranslateText('Mission view')}>
            {missionViews.map((view) => (
                <Button
                    key={view}
                    type="button"
                    variant={activeView === view ? 'contained' : 'ghost'}
                    aria-pressed={activeView === view}
                    onClick={() => onSelectView(view)}
                >
                    {TranslateText(viewLabels[view])}
                </Button>
            ))}
        </ViewOptions>
    )
}
