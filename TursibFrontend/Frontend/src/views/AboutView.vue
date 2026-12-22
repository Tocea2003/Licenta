<template>
  <div class="pg-body">
    <PageHeader title="Tursib Tracker" :subtitle="t('appTagline')" back-to="/settings" />

    <div class="about-content">

      <!-- Despre -->
      <section class="pg-section">
        <h2 class="pg-section-label">{{ t('aboutAppTitle') }}</h2>
        <p class="section-text">{{ t('aboutAppText1') }}</p>
        <p class="section-text">{{ t('aboutAppText2') }}</p>
      </section>

      <!-- Funcționalități -->
      <section class="pg-section">
        <h2 class="pg-section-label">{{ t('features') }}</h2>
        <div class="features-grid">
          <div class="feature-card pg-card">
            <span class="feature-icon" aria-hidden="true"><MapIcon :size="18" /></span>
            <strong>{{ t('featureInteractiveMap') }}</strong>
            <span>{{ t('featureInteractiveMapDesc') }}</span>
          </div>
          <div class="feature-card pg-card">
            <span class="feature-icon" aria-hidden="true"><Clock :size="18" /></span>
            <strong>{{ t('featureRealtime') }}</strong>
            <span>{{ t('featureRealtimeDesc') }}</span>
          </div>
          <div class="feature-card pg-card">
            <span class="feature-icon" aria-hidden="true"><Route :size="18" /></span>
            <strong>{{ t('planning') }}</strong>
            <span>{{ t('featurePlanningDesc') }}</span>
          </div>
          <div class="feature-card pg-card">
            <span class="feature-icon" aria-hidden="true"><Ticket :size="18" /></span>
            <strong>{{ t('featureDigitalTickets') }}</strong>
            <span>{{ t('featureDigitalTicketsDesc') }}</span>
          </div>
          <div class="feature-card pg-card">
            <span class="feature-icon" aria-hidden="true"><Star :size="18" /></span>
            <strong>{{ t('favorites') }}</strong>
            <span>{{ t('featureFavoritesDesc') }}</span>
          </div>
          <div class="feature-card pg-card">
            <span class="feature-icon" aria-hidden="true"><BarChart3 :size="18" /></span>
            <strong>{{ t('statistics') }}</strong>
            <span>{{ t('featureStatisticsDesc') }}</span>
          </div>
        </div>
      </section>

      <!-- Info tehnic -->
      <section class="pg-section">
        <h2 class="pg-section-label">{{ t('technicalInfo') }}</h2>
        <div class="info-list pg-card">
          <div class="info-row">
            <span class="info-label">{{ t('version') }}</span>
            <span class="info-value">1.0.0</span>
          </div>
          <div class="info-row">
            <span class="info-label">Frontend</span>
            <span class="info-value">Vue 3 + TypeScript</span>
          </div>
          <div class="info-row">
            <span class="info-label">Backend</span>
            <span class="info-value">ASP.NET Core 9</span>
          </div>
          <div class="info-row">
            <span class="info-label">{{ t('map') }}</span>
            <span class="info-value">Leaflet + OpenStreetMap</span>
          </div>
          <div class="info-row">
            <span class="info-label">{{ t('gtfsData') }}</span>
            <span class="info-value">Tursib Sibiu</span>
          </div>
        </div>
      </section>

      <!-- Contact -->
      <section class="pg-section">
        <h2 class="pg-section-label">{{ t('resourcesSection') }}</h2>
        <div class="links-list pg-card">
          <a href="https://www.tursib.ro" target="_blank" rel="noopener" class="ext-link">
            <Globe :size="18" aria-hidden="true" />
            <span>tursib.ro — {{ t('officialSite') }}</span>
            <ExternalLink :size="14" aria-hidden="true" />
          </a>
          <a href="https://www.tursib.ro/page/tarife" target="_blank" rel="noopener" class="ext-link">
            <Ticket :size="18" aria-hidden="true" />
            <span>{{ t('tursibFares') }}</span>
            <ExternalLink :size="14" aria-hidden="true" />
          </a>
        </div>
      </section>

      <!-- Footer -->
      <div class="about-footer">
        <span>{{ t('madeWithLove') }}</span>
        <span class="footer-sep">·</span>
        <span>Tursib Tracker © 2025</span>
      </div>

    </div>
  </div>
</template>

<script setup lang="ts">
import { BarChart3, Clock, ExternalLink, Globe, Map as MapIcon, Route, Star, Ticket } from 'lucide-vue-next'
import PageHeader from '@/components/page/PageHeader.vue'
import { useLanguage } from '@/composables/useLanguage'
const { t } = useLanguage()
</script>

<style scoped>
.about-content {
  display: flex;
  flex-direction: column;
  gap: 24px;
}

.section-text {
  margin: 0;
  line-height: 1.6;
}

.features-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 10px;
}

.feature-card {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 14px;
  font-size: 13px;
  color: var(--text-secondary);
}

.feature-card strong {
  font-size: 15px;
  color: var(--text-primary);
}

.feature-icon {
  width: 32px;
  height: 32px;
  margin-bottom: 6px;
  border-radius: var(--radius-md);
  background: var(--bg-tertiary);
  color: var(--text-primary);
  display: flex;
  align-items: center;
  justify-content: center;
}

.info-list,
.links-list {
  display: flex;
  flex-direction: column;
}

.info-row {
  display: flex;
  justify-content: space-between;
  gap: 12px;
  padding: 12px 14px;
  border-bottom: 1px solid var(--border-subtle);
  font-size: 14px;
}

.info-row:last-child {
  border-bottom: none;
}

.info-label {
  color: var(--text-secondary);
}

.info-value {
  font-weight: var(--fw-semibold);
  text-align: right;
}

.ext-link {
  display: flex;
  align-items: center;
  gap: 12px;
  min-height: 52px;
  padding: 0 14px;
  border-bottom: 1px solid var(--border-subtle);
  color: var(--text-primary);
  font-weight: var(--fw-semibold);
}

.ext-link:last-child {
  border-bottom: none;
}

.ext-link span {
  flex: 1;
}

.ext-link:hover {
  background: var(--bg-secondary);
  color: var(--text-primary);
}

.about-footer {
  display: flex;
  justify-content: center;
  gap: 6px;
  font-size: 13px;
  color: var(--text-secondary);
}
</style>
