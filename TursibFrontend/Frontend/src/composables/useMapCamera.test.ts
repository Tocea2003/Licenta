import { afterEach, describe, expect, it, vi } from 'vitest'
import { ref, shallowRef } from 'vue'
import L from 'leaflet'
import type { SheetSnap } from '@/utils/sheetSnap'
import { useMapCamera } from './useMapCamera'

const setup = (sheet: SheetSnap | null = null, phone = false) => {
  const component = shallowRef<{ leafletObject?: L.Map } | null>(null)
  const beforeMove = vi.fn()
  const camera = useMapCamera({
    component,
    isPhone: ref(phone),
    sheet: () => sheet,
    card: () => undefined,
    beforeMove,
  })
  const map = L.map(document.createElement('div'), { center: [45.797, 24.1523], zoom: 13 })
  const ready = () => {
    component.value = { leafletObject: map }
    camera.onReady(map)
  }
  return { camera, map, ready, beforeMove }
}

describe('useMapCamera', () => {
  afterEach(() => vi.restoreAllMocks())

  it('applies a position asked for before the map was ready', () => {
    const { camera, map, ready, beforeMove } = setup()
    camera.centerMap(45.75, 24.1, 16)
    expect(beforeMove).toHaveBeenCalled()
    expect(camera.zoom.value).toBe(16)

    ready()
    expect([map.getCenter().lat, map.getCenter().lng, map.getZoom()]).toEqual([45.75, 24.1, 16])
    expect(map.getPane('casingPane')!.style.zIndex).toBe('390')
  })

  it('moves the centre below the point while the nearby sheet covers the bottom', () => {
    const { camera, map, ready } = setup('half', true)
    ready()
    camera.centerMap(45.75, 24.1, 16)

    expect(map.getCenter().lat).toBeLessThan(45.75)
    expect(camera.center.value[0]).toBeLessThan(45.75)
  })

  it('frames a trip with room for its panel', () => {
    const { camera, map, ready } = setup()
    const fit = vi.spyOn(map, 'fitBounds').mockReturnValue(map)
    camera.fitTrip([[45.7, 24.1], [45.8, 24.2]]) // harta nu e gata: nimic de făcut
    expect(fit).not.toHaveBeenCalled()

    ready()
    camera.fitTrip([[45.7, 24.1], [45.8, 24.2]])
    expect(fit.mock.calls[0]![1]).toHaveProperty('paddingTopLeft')
  })

  it('has no covered edges on a wide screen', () => {
    const { camera, ready } = setup()
    ready()
    expect(camera.insets()).toEqual({ top: 0, right: 0, bottom: 0, left: 0 })
  })
})
