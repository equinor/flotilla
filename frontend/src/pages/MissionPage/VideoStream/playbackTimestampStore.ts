export interface PlaybackTimestampStore {
    subscribe: (listener: () => void) => () => void
    getTimestamp: () => number | undefined
    setTimestamp: (timestamp: number | undefined) => void
}

export const createPlaybackTimestampStore = (): PlaybackTimestampStore => {
    let timestamp: number | undefined
    const listeners = new Set<() => void>()
    return {
        subscribe: (listener) => {
            listeners.add(listener)
            return () => listeners.delete(listener)
        },
        getTimestamp: () => timestamp,
        setTimestamp: (nextTimestamp) => {
            if (nextTimestamp === timestamp) return
            timestamp = nextTimestamp
            listeners.forEach((listener) => listener())
        },
    }
}
