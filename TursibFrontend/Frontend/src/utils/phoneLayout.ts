// Cât din harta de telefon e acoperit: bara de jos, căutarea cu filtrele și panoul „Lângă tine”.
import { SHEET_COLLAPSED_PX, SHEET_HALF_PX, type SheetSnap } from '@/utils/sheetSnap'

export const PHONE_NAV_PX = 76
/** Căutarea și chip-urile de filtrare. */
export const PHONE_TOP_PX = 126

export const sheetCoverPx = (snap: SheetSnap): number => (snap === 'collapsed' ? SHEET_COLLAPSED_PX : SHEET_HALF_PX)

/** Cu cât trebuie coborât centrul cerut (px) ca punctul să apară deasupra panoului, nu sub el. */
export const aboveSheetShiftPx = (snap: SheetSnap): number => (PHONE_NAV_PX + sheetCoverPx(snap) - PHONE_TOP_PX) / 2

/** Marginile la încadrarea liniei alese, ca să nu intre sub controale. */
export function routeFitPadding(phone: boolean): { topLeft: [number, number]; bottomRight: [number, number] } {
  return phone
    ? { topLeft: [32, PHONE_TOP_PX + 64], bottomRight: [32, PHONE_NAV_PX + SHEET_COLLAPSED_PX + 24] }
    : { topLeft: [48, 64], bottomRight: [88, 112] }
}
