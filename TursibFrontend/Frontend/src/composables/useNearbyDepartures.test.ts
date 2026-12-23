import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, ref } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import apiService from '@/services/apiService'
import { useNearbyDepartures } from './useNearbyDepartures'

vi.mock('@/services/apiService', () => ({ default: { getStationSchedule: vi.fn(), getStopPredictions: vi.fn() } }))
vi.mock('@/stores/liveBuses', () => ({ useLiveBusesStore: () => ({ source: null, buses: [] }) }))

const api = vi.mocked(apiService)
const at = (iso: string) => vi.setSystemTime(new Date(`${iso}+02:00`))
const entry = (serviceDate: string, departureTime: string) => ({
  routeId: 1, routeNumber: '1', routeName: 'Linia 1', directionId: 0,
  arrivalTime: departureTime, departureTime, serviceDate,
})

describe('useNearbyDepartures across midnight', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.resetAllMocks()
    vi.useFakeTimers({ toFake: ['Date', 'setInterval', 'clearInterval'] })
    at('2026-12-23T23:59:50')
  })
  afterEach(() => { vi.useRealTimers() })

  it('loads the timetable again when the date changes', async () => {
    api.getStationSchedule.mockResolvedValueOnce([entry('2026-12-23', '23:00:00')])
    api.getStationSchedule.mockResolvedValue([entry('2026-12-24', '00:30:00')])
    const stops = ref([{ station: { id: 1, name: 'Gara', latitude: 45.8, longitude: 24.16 }, distanceM: 10 }])
    let nearby!: ReturnType<typeof useNearbyDepartures>
    const wrapper = mount(defineComponent({
      setup() {
        nearby = useNearbyDepartures(stops, ref({ routeColors: {}, routeNumbers: {} }), ref(null))
        return () => h('div')
      },
    }))
    await flushPromises()

    at('2026-12-24T00:00:10')
    vi.advanceTimersByTime(5000)
    await flushPromises()

    expect(api.getStationSchedule).toHaveBeenCalledTimes(2)
    expect(nearby.rows.value[0]!.departures.map(d => d.clock)).toEqual(['00:30'])
    wrapper.unmount()
  })
})
