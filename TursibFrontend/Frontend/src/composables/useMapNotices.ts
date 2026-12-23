// Mesajele scurte de peste hartă: toast-ul și confirmarea alertelor de sosire.

import { ref } from 'vue'

export type NoticeType = 'success' | 'error' | 'info'

export interface Notice {
  message: string
  type: NoticeType
}

const TOAST_MS = 3000
const FEEDBACK_MS = 4200

export function useMapNotices() {
  const toast = ref<Notice>({ message: '', type: 'success' })
  const feedback = ref<Notice | null>(null)
  let toastTimer: ReturnType<typeof setTimeout> | null = null
  let feedbackTimer: ReturnType<typeof setTimeout> | null = null

  function showToast(message: string, type: NoticeType = 'success') {
    toast.value = { message, type }
    if (toastTimer) clearTimeout(toastTimer)
    toastTimer = setTimeout(() => { toast.value = { ...toast.value, message: '' } }, TOAST_MS)
  }

  function showFeedback(message: string, type: NoticeType = 'info') {
    feedback.value = { message, type }
    if (feedbackTimer) clearTimeout(feedbackTimer)
    feedbackTimer = setTimeout(() => { feedback.value = null }, FEEDBACK_MS)
  }

  return { toast, feedback, showToast, showFeedback }
}
