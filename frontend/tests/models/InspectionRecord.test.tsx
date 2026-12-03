import { act } from 'react'
import { createRoot } from 'react-dom/client'
import { expect, test, vi } from 'vitest'
import { InspectionRecord, inspectionRecordToInspectionData } from 'models/InspectionRecord'
import { ResultAnalysis } from 'pages/MissionPage/MissionResults/ResultAnalysis'

vi.mock('contexts/LanguageContext', () => ({
    useLanguageContext: () => ({ TranslateText: (text: string) => text }),
}))

const record: InspectionRecord = {
    id: 'record-1',
    inspectionId: 'inspection-1',
    installationCode: 'installation',
    createdAt: new Date('2026-10-14T06:00:00Z'),
    inspectionType: 'image',
    tag: 'tag-1',
    targetPosition: { x: 0, y: 0, z: 0 },
    robotPose: {
        position: { x: 0, y: 0, z: 0 },
        orientation: { x: 0, y: 0, z: 0, w: 1 },
    },
    inspectionDescription: 'Inspection',
    robotName: 'robot-1',
    timestamp: 0,
    analysisGroupId: 'group-1',
    analyses: [
        {
            id: 'analysis-1',
            name: 'Oil level',
            analysisType: 'CLOE',
            createdAt: '2026-10-14T06:00:00Z',
            anonymizedSAS: 'https://example.test/inspection.jpg',
            result: {
                analysisId: 'analysis-1',
                analysisType: 'CLOE',
                value: null,
                unit: null,
                confidence: null,
                warning: null,
            },
        },
    ],
}

test('a nullable API result does not crash analysis rendering', async () => {
    const inspection = inspectionRecordToInspectionData(record)!
    expect(inspection.value).toBeUndefined()
    expect(inspection.unit).toBeUndefined()
    expect(inspection.confidence).toBeUndefined()
    expect(inspection.warning).toBeUndefined()

    vi.stubGlobal('IS_REACT_ACT_ENVIRONMENT', true)
    const container = document.createElement('div')
    const root = createRoot(container)
    try {
        await act(async () => root.render(<ResultAnalysis inspection={inspection} />))
        expect(container.textContent).toBe('')
        await act(async () => root.render(<ResultAnalysis inspection={{ ...inspection, value: '0.8' }} />))
        expect(container.textContent).toBe('Level: 80 %')
    } finally {
        act(() => root.unmount())
        vi.unstubAllGlobals()
    }
})

const acousticRecord: InspectionRecord = {
    ...record,
    inspectionType: 'AcousticMeasurement',
    analyses: [
        {
            id: 'analysis-2',
            name: 'Anonymize',
            analysisType: 'AnonymizeAcoustic',
            createdAt: '2026-10-14T06:00:00Z',
            anonymizedSAS: 'https://example.test/clip.mp4',
        },
    ],
    results: [
        {
            id: 'result-1',
            inspectionRecordId: 'record-1',
            source: 'Isar',
            analysisType: 'AcousticMeasurement',
            createdAt: '2026-10-14T06:00:00Z',
            detection: true,
        },
    ],
}

test('a persisted acoustic detection is shown as a finding', () => {
    const inspection = inspectionRecordToInspectionData(acousticRecord)!
    expect(inspection.analysisType).toBe('AcousticMeasurement')
    expect(inspection.value).toBe('true')
    expect(inspection.warning).toBe('Leak detected')
    expect(inspection.analysisRunId).toBeUndefined()
})

test('a persisted acoustic no-detection is a neutral value without a warning', () => {
    const inspection = inspectionRecordToInspectionData({
        ...acousticRecord,
        results: [{ ...acousticRecord.results![0], detection: false }],
    })!
    expect(inspection.value).toBe('false')
    expect(inspection.warning).toBeUndefined()
})

test('a persisted result takes precedence over the workflow result', () => {
    const inspection = inspectionRecordToInspectionData({
        ...record,
        results: [
            {
                id: 'result-2',
                inspectionRecordId: 'record-1',
                workflowId: 'workflow-1',
                source: 'Argo',
                analysisType: 'CLOE',
                createdAt: '2026-10-14T06:00:00Z',
                value: 0.8,
                confidence: 0.93,
            },
        ],
    })!
    expect(inspection.value).toBe('0.80')
    expect(inspection.confidence).toBeCloseTo(93)
})
