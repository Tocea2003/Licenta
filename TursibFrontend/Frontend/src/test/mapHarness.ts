// Harness pentru testele hărții: componentele vue-leaflet devin elemente simple, ca să putem citi
// din DOM ce linii și markeri ar fi desenați. Harta în sine este una Leaflet reală.
import { defineComponent, h, onMounted, shallowRef } from 'vue'
import L from 'leaflet'

/** Hărțile create de harness; ultima e cea a testului curent. */
export const fakeMaps: L.Map[] = []

const LMap = defineComponent({
  name: 'LMap',
  emits: ['ready'],
  setup(_, { slots, emit, expose }) {
    const root = shallowRef<HTMLElement>()
    const leafletObject = shallowRef<L.Map>()
    onMounted(() => {
      leafletObject.value = L.map(root.value!, { center: [45.797, 24.1523], zoom: 13 })
      fakeMaps.push(leafletObject.value)
      emit('ready', leafletObject.value)
    })
    expose({ get leafletObject() { return leafletObject.value } })
    return () => h('div', { ref: root, class: 'fake-map' }, slots.default?.())
  },
})

const LPolyline = defineComponent({
  name: 'LPolyline',
  inheritAttrs: false,
  setup(_, { attrs }) {
    return () => h('div', {
      class: 'fake-polyline',
      'data-line': JSON.stringify(Object.fromEntries(Object.entries(attrs).filter(([key]) => !key.startsWith('data-')))),
    })
  },
})

const LMarker = defineComponent({
  name: 'LMarker',
  inheritAttrs: false,
  setup(_, { attrs, slots }) {
    return () => h('div', {
      class: 'fake-marker',
      'data-at': JSON.stringify(attrs['lat-lng'] ?? attrs.latLng),
      onFakepopupopen: attrs.onPopupopen as (() => void) | undefined,
      onFakepopupclose: attrs.onPopupclose as (() => void) | undefined,
    }, slots.default?.())
  },
})

const passthrough = (name: string, className: string, stopClicks = false) => defineComponent({
  name,
  inheritAttrs: false,
  setup(_, { slots }) {
    // popup-urile Leaflet nu lasă apăsările să ajungă la hartă
    const onClick = stopClicks ? (event: Event) => event.stopPropagation() : undefined
    return () => h('div', { class: className, onClick }, slots.default?.())
  },
})

export const vueLeafletFakes = {
  LMap,
  LPolyline,
  LMarker,
  LIcon: passthrough('LIcon', 'fake-icon'),
  LPopup: passthrough('LPopup', 'fake-popup', true),
  LTileLayer: passthrough('LTileLayer', 'fake-tiles'),
}

/** Liniile desenate, în ordinea din DOM (ordinea în care se suprapun). */
export const drawnLines = (root: Element) =>
  [...root.querySelectorAll('.fake-polyline')].map(el => JSON.parse(el.getAttribute('data-line')!) as Record<string, unknown>)

/** Markerii declarativi: poziția, clasele iconiței și textul popup-ului. */
export const drawnMarkers = (root: Element) =>
  [...root.querySelectorAll('.fake-marker')].map(el => ({
    at: JSON.parse(el.getAttribute('data-at')!) as [number, number],
    icon: el.querySelector('.fake-icon > *')?.getAttribute('class') ?? '',
    popup: el.querySelector('.fake-popup')?.textContent?.replace(/\s+/g, ' ').trim() ?? '',
  }))
