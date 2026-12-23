// Autobuzul ales și urmărirea lui pe hartă. Urmărirea se oprește când utilizatorul trage harta.

import { computed, nextTick, onScopeDispose, ref, watch, type ShallowRef } from 'vue'
import L from 'leaflet'
import type { BusLocation } from '@/types/bus'
import { centerShift, type Insets } from '@/utils/mapCamera'
import { prefersReducedMotion } from '@/utils/motion'

const FOLLOW_ZOOM = 15

export interface BusSelectionOptions {
  map: ShallowRef<L.Map | null>
  buses: () => readonly BusLocation[]
  /** ce parte din hartă e acoperită (card, panoul de jos) */
  insets: () => Insets
  /** autobuzul ales nu mai e în datele live */
  onLost: () => void
}

export function useBusSelection(options: BusSelectionOptions) {
  const selectedId = ref<string | null>(null)
  const following = ref(false)
  const bus = computed(() =>
    selectedId.value === null ? null : options.buses().find(b => b.id === selectedId.value) ?? null)
  /** cât zboară harta spre autobuz nu o întrerupem cu o altă mutare */
  let flying = false

  function target(map: L.Map, latitude: number, longitude: number, zoom: number): L.LatLng {
    const shift = centerShift(options.insets())
    return map.unproject(map.project([latitude, longitude], zoom).add([shift.x, shift.y]), zoom)
  }

  async function focus() {
    await nextTick() // cardul trebuie să existe ca să știm cât acoperă
    const map = options.map.value
    const current = bus.value
    if (!map || !current || !following.value) return
    const zoom = Math.max(map.getZoom(), FOLLOW_ZOOM)
    const center = target(map, current.latitude, current.longitude, zoom)
    if (prefersReducedMotion()) {
      map.setView(center, zoom, { animate: false })
      return
    }
    flying = true
    map.once('moveend', () => { flying = false })
    map.flyTo(center, zoom, { duration: 0.7 })
  }

  function select(id: string) {
    selectedId.value = id
    following.value = true
    void focus()
  }

  function resume() {
    following.value = true
    void focus()
  }

  function stopFollowing() {
    following.value = false
    flying = false
  }

  function deselect() {
    selectedId.value = null
    stopFollowing()
  }

  watch(
    () => (bus.value ? `${bus.value.latitude},${bus.value.longitude}` : null),
    position => {
      if (position === null) {
        if (selectedId.value === null) return
        deselect()
        options.onLost()
        return
      }
      const map = options.map.value
      const current = bus.value
      // în timpul unui zoom o mutare ar întrerupe animația
      if (!map || !current || !following.value || flying || map.getContainer().classList.contains('map-zooming')) return
      const zoom = map.getZoom()
      map.panTo(target(map, current.latitude, current.longitude, zoom), {
        animate: !prefersReducedMotion(),
        duration: 0.5,
        easeLinearity: 1
      })
    },
  )

  watch(options.map, (map, previous) => {
    previous?.off('dragstart', stopFollowing)
    map?.on('dragstart', stopFollowing)
  }, { immediate: true })
  onScopeDispose(() => options.map.value?.off('dragstart', stopFollowing))

  return { selectedId, following, bus, select, resume, stopFollowing, deselect }
}
