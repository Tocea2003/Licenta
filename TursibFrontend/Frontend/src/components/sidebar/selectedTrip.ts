// Varianta aleasă în panou. MapView dă panourilor de pe hartă doar o parte din ea
// (fără ore și fără segmente), așa că panourile o citesc de aici.
import { shallowRef } from 'vue'
import type { PlanResult } from '@/components/Sidebar.vue'

export const selectedTrip = shallowRef<PlanResult | null>(null)
