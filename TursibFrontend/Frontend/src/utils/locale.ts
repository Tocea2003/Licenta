import type { Language } from '@/composables/useLanguage'

const LOCALES: Record<Language, string> = { ro: 'ro-RO', en: 'en-GB', de: 'de-DE' }

/** Locale-ul folosit la formatarea datelor și orelor pentru limba aleasă. */
export const localeFor = (language: Language): string => LOCALES[language]
