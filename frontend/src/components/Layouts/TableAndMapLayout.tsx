import { ReactNode } from 'react'
import styled from 'styled-components'
import { ContentCard } from 'components/Styles/StyledComponents'

const Layout = styled.div`
    display: grid;
    width: 100%;
    max-width: 100%;
    gap: 2rem;
`

const PrimarySection = styled(ContentCard)`
    min-width: 0;
`

const TableAndMap = styled.div`
    display: flex;
    flex-wrap: wrap;
    align-items: flex-start;
    gap: 30px;
    overflow-x: auto;
`

const TableSlot = styled.div`
    flex: 0 1 auto;
    min-width: 0;
    max-width: 100%;
`

const MapSlot = styled.div`
    flex: 1 1 min(400px, 100%);
    max-width: 500px;
    min-width: 0;
`

const FullWidthRows = styled.div`
    /* Scrolling rows must not contribute to the table/map's intrinsic width. */
    contain: inline-size;
    display: grid;
    gap: 2rem;
`

export const TableAndMapLayout = ({
    title,
    table,
    map,
    children,
}: {
    title: ReactNode
    table: ReactNode
    map?: ReactNode
    children?: ReactNode
}) => (
    <Layout>
        <PrimarySection>
            {title}
            <TableAndMap>
                <TableSlot>{table}</TableSlot>
                {map && <MapSlot>{map}</MapSlot>}
            </TableAndMap>
        </PrimarySection>
        {children && <FullWidthRows>{children}</FullWidthRows>}
    </Layout>
)
