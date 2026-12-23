<script setup lang="ts">
import { Heart, Map as MapIcon, Ticket } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'

const { t } = useLanguage()

const features = [
  { icon: MapIcon, key: 'pageAuthFeatureMap' },
  { icon: Heart, key: 'pageAuthFeatureFavorites' },
  { icon: Ticket, key: 'pageAuthFeatureTickets' }
]
</script>

<template>
  <aside class="auth-aside">
    <p class="auth-aside-title">{{ t('pageAuthHeadline') }}</p>
    <ul>
      <li v-for="feature in features" :key="feature.key">
        <span class="auth-aside-icon" aria-hidden="true"><component :is="feature.icon" :size="20" /></span>
        <span>{{ t(feature.key) }}</span>
      </li>
    </ul>
  </aside>
</template>
