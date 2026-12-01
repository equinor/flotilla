import styled from 'styled-components'
import compass from 'mediaAssets/compass.png'

const StyledCompass = styled.img`
    position: absolute;
    right: 10px;
    bottom: 10px;
    z-index: 1;
    pointer-events: none;
    box-sizing: content-box;
    height: 56px;
    padding: 4px 6px;
    border-radius: 4px;
    background: rgba(255, 255, 255, 0.9);
    border: 1px solid rgba(0, 0, 0, 0.15);
`

export const MapCompass = () => {
    return <StyledCompass src={compass} alt="" />
}
