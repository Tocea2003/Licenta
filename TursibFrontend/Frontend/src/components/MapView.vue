<template>

  <div class="map-container" :class="nearbySheetVisible ? `map-container--sheet-${sheetSnap === 'collapsed' ? 'collapsed' : 'half'}` : ''">
    <!-- Buton pentru ascunderea/afișarea sidebar-ului -->
    <!-- Pe telefon planificatorul se deschide din bara de jos și din căutare -->
    <button
      v-if="!isPhone"
      type="button"
      @click="showSidebar = !showSidebar; emit('sidebarToggle', showSidebar)"
      class="sidebar-toggle-btn"
      :title="showSidebar ? t('hideSidebar') : t('showSidebar')"
      :aria-label="showSidebar ? t('hideSidebar') : t('showSidebar')"
      :aria-expanded="showSidebar"
    >
      <PanelLeftClose v-if="showSidebar" :size="20" aria-hidden="true" />
      <PanelLeftOpen v-else :size="20" aria-hidden="true" />
    </button>

    <!-- Enhanced Search pentru stații și adrese -->
    <EnhancedSearch
      v-if="isPhone || (showSidebar && !(showDirections || showMultimodal || showTransfer))"
      :stations="allStations"
      :phone="isPhone"
      :placeholder="isPhone ? t('homeSearchPlaceholder') : ''"
      :show-plan-link="isPhone"
      @plan-requested="emit('openPlanner')"
      :user-location="userLocation"
      :trip-mode="tripMode"
      :directions-active="showDirections || showMultimodal || showTransfer"
      @station-selected="handleStationSelected"
      @station-notification-requested="handleStationNotificationRequested"
      @address-selected="handleAddressSelected"
      @walking-directions-requested="handleWalkingDirectionsRequested"
      @multimodal-route-requested="handleMultimodalRouteRequested"
      @route-search-requested="handleRouteSearchRequested"
    >
      <template v-if="isPhone" #trailing>
        <AccountButton
          :username="currentUser?.username ?? ''"
          :is-authenticated="isAuthenticated"
          :is-admin="isAdmin"
          :is-dark="isDarkMode"
          @menu="handleMenuAction"
          @toggle-language="toggleLanguage"
          @toggle-dark="toggleDarkMode"
        />
      </template>
    </EnhancedSearch>

    <LineFilterChips
      v-if="nearbySheetVisible"
      :model-value="lineFilter"
      @update:model-value="selectLineFilter"
    />

    <NearbySheet
      v-if="nearbySheetVisible"
      v-model:snap="sheetSnap"
      :stations="allStations"
      :stations-status="stationsStatus"
      :user-location="userLocation"
      :map-center="viewCenter"
      :locating="locating"
      :location-problem="locationProblem"
      :filter="lineFilter"
      :favorite-state="favoriteState"
      :favorite-route-ids="favoriteRouteIds"
      :route-colors="routeColors"
      :route-numbers="routeNumbers"
      :live="hasLivePositions"
      @request-location="locate"
      @location-found="handleLocationFound"
      @retry-stations="emit('retryStations')"
      @retry-favorites="retryFavoriteLines"
      @sign-in="router.push('/login')"
    />

    <MapControls
      v-if="!isPhone"
      :show-all-buses="showAllBuses"
      :is-dark="isDarkMode"
      :is-authenticated="isAuthenticated"
      :is-admin="isAdmin"
      @location-found="handleLocationFound"
      @toggle-buses="showAllBuses = !showAllBuses"
      @toggle-language="toggleLanguage"
      @toggle-dark="toggleDarkMode"
      @zoom-in="map?.leafletObject?.zoomIn()"
      @zoom-out="map?.leafletObject?.zoomOut()"
      @menu="handleMenuAction"
    />

    <!-- Toast Notifications -->
    <transition name="toast">
      <div v-if="toastMessage" class="toast-notification" :class="'toast--' + toastType">
        {{ toastMessage }}
      </div>
    </transition>

    <MapStatusDock
      :status="liveStatus"
      :title="statusText.title"
      :detail="statusText.detail"
      :api-state="apiState"
      :needs-reload="needsReload"
      :route="shownRoute"
      :compact="showDirections || showMultimodal || showTransfer"
      :timetable="timetableMode"
      :timetable-running="timetable.running.value"
      @close-route="closeRouteView"
      @retry="checkApi"
      @reload="reloadPage"
      @toggle-timetable="toggleTimetable"
    >
      <BusCard
        v-if="busCard"
        ref="busCardRef"
        v-bind="busCard"
        :following="selection.following.value"
        @close="selection.deselect"
        @follow="selection.following.value ? selection.stopFollowing() : selection.resume()"
      />
    </MapStatusDock>

    <div
      v-if="notificationFeedback"
      class="notification-feedback"
      :class="notificationFeedback.type"
      role="status"
      aria-live="polite"
    >
      {{ notificationFeedback.message }}
    </div>
    
    <!-- Panoul multimodal (mers pe jos + autobuz + mers pe jos) -->
    <MultimodalDirections
      v-if="showMultimodal && !showTransfer"
      :visible="showMultimodal"
      :start-location="multimodalData.startLocation"
      :end-location="multimodalData.endLocation"
      :boarding-station="multimodalData.boardingStation"
      :alighting-station="multimodalData.alightingStation"
      :bus-line="multimodalData.busLine"
      :bus-color="multimodalData.busColor"
      :bus-stations-list="multimodalData.busStationsList"
      :first-walk-distance="multimodalData.firstWalkDistance"
      :first-walk-time="multimodalData.firstWalkTime"
      :second-walk-distance="multimodalData.secondWalkDistance"
      :second-walk-time="multimodalData.secondWalkTime"
      :bus-time="multimodalData.busTime"
      :bus-stations-count="multimodalData.busStationsCount"
      :bus-start-time="multimodalData.busStartTime"
      :bus-end-time="multimodalData.busEndTime"
      :departure-time="multimodalData.departureTime"
      :arrival-time="multimodalData.arrivalTime"
      @close="closeMultimodal"
    />
    
    <!-- Panoul pentru trasee cu transfer -->
    <TransferRoute
      v-if="showTransfer"
      :visible="showTransfer"
      :start-name="transferData.startName"
      :end-name="transferData.endName"
      :boarding-station="transferData.boardingStation"
      :transfer-station="transferData.transferStation"
      :transfer-station-2="transferData.transferStation2"
      :alighting-station="transferData.alightingStation"
      :route1-number="transferData.route1Number"
      :route1-color="transferData.route1Color"
      :route1-stations-count="transferData.route1StationsCount"
      :route2-number="transferData.route2Number"
      :route2-color="transferData.route2Color"
      :route2-stations-count="transferData.route2StationsCount"
      :route3-number="transferData.route3Number"
      :route3-color="transferData.route3Color"
      :route3-stations-count="transferData.route3StationsCount"
      :first-walk-distance="transferData.firstWalkDistance"
      :first-walk-time="transferData.firstWalkTime"
      :bus-time1="transferData.busTime1"
      :bus-time2="transferData.busTime2"
      :bus-time3="transferData.busTime3"
      :second-walk-distance="transferData.secondWalkDistance"
      :second-walk-time="transferData.secondWalkTime"
      :bus1-start-time="transferData.bus1StartTime"
      :bus1-end-time="transferData.bus1EndTime"
      :bus2-start-time="transferData.bus2StartTime"
      :bus2-end-time="transferData.bus2EndTime"
      :bus3-start-time="transferData.bus3StartTime"
      :bus3-end-time="transferData.bus3EndTime"
      :departure-time="transferData.departureTime"
      :arrival-time="transferData.arrivalTime"
      @close="closeTransfer"
    />
    
    <!-- Panoul pentru istoric călătorii -->
    <TripHistory
      :visible="showTripHistory"
      @close="showTripHistory = false"
      @select-trip="handleTripSelected"
    />
    
    <!-- Panoul de direcții de mers pe jos (pentru căutări simple) -->
    <WalkingDirections
      v-if="!showMultimodal && !showTransfer"
      :visible="showDirections"
      :start-lat="walkingStart?.lat"
      :start-lon="walkingStart?.lon"
      :end-lat="walkingEnd?.lat"
      :end-lon="walkingEnd?.lon"
      :start-name="walkingStart?.name"
      :end-name="walkingEnd?.name"
      @close="closeDirections"
      @route-calculated="handleWalkingRouteCalculated"
      @snapped-coordinates="handleSnappedCoordinates"
    />
    
    <!-- Panel pentru stații apropiate (înlocuiește markerele Leaflet) -->
    <NearbyStationsPanel
      :visible="showNearbyStations"
      :stations="nearbyStations"
      :active-notification-station-id="getNotificationSettings().enabled ? getNotificationSettings().stationId : null"
      :active-notification-route-id="getNotificationSettings().enabled ? getNotificationSettings().routeId : null"
      :get-station-e-t-as="getStationETAs"
      :live-available="hasLivePositions"
      @close="showNearbyStations = false"
      @toggleNotification="handleNotificationToggle"
    />
    
    <!-- Alternative Routes Panel -->
    <AlternativeRoutesPanel
      v-if="showAlternatives"
      :routes="alternativeRoutes"
      @close="showAlternatives = false"
      @select-route="handleAlternativeRouteSelected"
    />

    <l-map

      v-if="isReady"

      ref="map"

      :zoom="zoom"

      :center="center"

      :options="mapOptions"

      style="height: 100%; width: 100%"

      @ready="onMapReady"

    >

      <!-- Layer-ul de tile-uri (harta de bază) -->

      <l-tile-layer
        :url="tileUrl"
        :attribution="attribution"
        class-name="map-tiles"
      />

      <!-- Marker pentru locația utilizatorului -->
      <l-marker
        v-if="userLocation"
        :lat-lng="[userLocation.lat, userLocation.lon]"
      >
        <l-icon :icon-size="[18, 18]" :icon-anchor="[9, 9]" class-name="map-divicon">
          <div class="user-dot"></div>
        </l-icon>
        <l-popup>
          <strong>{{ t('youAreHere') }}</strong>
        </l-popup>
      </l-marker>
      
      <!-- Marker pentru adresa selectată -->
      <l-marker
        v-if="selectedAddress"
        :lat-lng="[selectedAddress.lat, selectedAddress.lon]"
      >
        <l-icon :icon-size="[26, 34]" :icon-anchor="[13, 34]" class-name="map-divicon">
          <div class="drop-pin"><MapPin :size="14" aria-hidden="true" /></div>
        </l-icon>
        <l-popup>
          <strong>{{ selectedAddress.name }}</strong>
        </l-popup>
      </l-marker>
      
      <!-- Pin plasat de utilizator pe hartă -->
      <l-marker
        v-if="pinnedLocation"
        :lat-lng="[pinnedLocation.lat, pinnedLocation.lon]"
      >
        <l-icon :icon-size="[26, 34]" :icon-anchor="[13, 34]" :popup-anchor="[0, -32]" class-name="map-divicon">
          <div class="drop-pin drop-pin--accent"><MapPin :size="14" aria-hidden="true" /></div>
        </l-icon>
        <l-popup :options="{ minWidth: 200, maxWidth: 280 }">
          <div class="pin-popup">
            <div class="pin-popup-address">
              <strong>{{ pinnedLocation.name }}</strong>
            </div>
            <div class="pin-popup-actions">
              <button type="button" class="pin-action-btn pin-action-btn--primary" @click="pinNavigateHere">
                <Navigation :size="16" aria-hidden="true" />{{ t('navigateHere') }}
              </button>
              <button type="button" class="pin-action-btn" @click="pinSearchFrom">
                <MapPin :size="16" aria-hidden="true" />{{ t('departFromHere') }}
              </button>
              <button type="button" class="pin-action-btn" @click="pinAddFavorite">
                <Star :size="16" aria-hidden="true" />{{ t('addToFavoritesAction') }}
              </button>
              <button type="button" class="pin-action-btn pin-action-btn--close" @click="pinClose">
                <X :size="16" aria-hidden="true" />{{ t('closePin') }}
              </button>
            </div>
          </div>
        </l-popup>
      </l-marker>

      <!-- Markere pentru coordonatele snapped (puncte exacte pe stradă) -->
      <l-marker
        v-if="snappedStart && showDirections"
        :lat-lng="[snappedStart.lat, snappedStart.lon]"
      >
        <l-icon
          :icon-size="[20, 20]"
          :icon-anchor="[10, 10]"
        >
          <div class="snapped-marker start"></div>
        </l-icon>
        <l-popup>
          <strong>{{ t('routeStart') }}</strong><br>
          <small>{{ t('streetPoint') }}</small>
        </l-popup>
      </l-marker>
      
      <l-marker
        v-if="snappedEnd && showDirections"
        :lat-lng="[snappedEnd.lat, snappedEnd.lon]"
      >
        <l-icon
          :icon-size="[20, 20]"
          :icon-anchor="[10, 10]"
        >
          <div class="snapped-marker end"></div>
        </l-icon>
        <l-popup>
          <strong>{{ t('routeEnd') }}</strong><br>
          <small>{{ t('streetPoint') }}</small>
        </l-popup>
      </l-marker>

      <!-- Stațiile traseului ales, cu sosirile live în popup -->
      <template v-if="stations && stations.length > 0">
        <l-marker
          v-for="(station, index) in stations"
          :key="`route-${station.id}`"
          :lat-lng="[station.latitude, station.longitude]"
          :options="{ title: station.name }"
          @popupopen="openStopId = station.id"
          @popupclose="openStopId = null"
        >
          <l-icon
            :icon-size="index === 0 || index === stations.length - 1 ? [24, 24] : [18, 18]"
            :icon-anchor="index === 0 || index === stations.length - 1 ? [12, 12] : [9, 9]"
            class-name="map-divicon"
          >
            <div
              class="route-stop"
              :class="{ 'route-stop--terminus': index === 0 || index === stations.length - 1 }"
              :style="{ '--line': effectiveRouteColor }"
            ></div>
          </l-icon>
          <l-popup :options="popupOptions">
            <StopPopup
              :name="station.name"
              :arrivals="openStopId === station.id ? openStopArrivals : []"
              :live="hasLivePositions"
            />
          </l-popup>
        </l-marker>
      </template>

      <!-- Linia traseului ales și numele stațiilor sunt desenate imperativ (useRouteLayer) -->

      <!-- Linia pentru segmentul de autobuz în modul multimodal (doar între stațiile de urcare și coborâre) -->
      <l-polyline
        v-if="multimodalBusPath.length > 0 && showMultimodal"
        :lat-lngs="multimodalBusPath"
        color="#ffffff"
        :weight="10"
        :opacity="0.95"
        pane="casingPane"
      />
      <l-polyline
        v-if="multimodalBusPath.length > 0 && showMultimodal"
        :lat-lngs="multimodalBusPath"
        :color="multimodalData.busColor"
        :weight="6"
        :opacity="1"
      />
      
      <!-- Linia VERDE - traseul complet al primului autobuz (doar dacă nu e mod plan) -->
      <l-polyline
        v-if="completeBusRoute1.length > 0 && !showMultimodal && !showTransfer"
        :lat-lngs="completeBusRoute1"
        color="#10b981"
        :weight="4"
        :opacity="0.6"
      />

      <!-- Linia ALBASTRĂ - traseul complet al celui de-al doilea autobuz (doar dacă nu e mod plan) -->
      <l-polyline
        v-if="completeBusRoute2.length > 0 && !showMultimodal && !showTransfer"
        :lat-lngs="completeBusRoute2"
        color="#3b82f6"
        :weight="4"
        :opacity="0.6"
      />

      <!-- Indicații doar pe jos (WalkingDirections): linie punctată -->
      <l-polyline
        v-if="walkingPath.length > 0 && showDirections && !showMultimodal && !showTransfer"
        :lat-lngs="walkingPath"
        :color="walkLineColor"
        :weight="5"
        :opacity="0.9"
        :dash-array="'1, 10'"
        line-cap="round"
      />

      <!-- Mers pe jos: origine → stație urcare (roșu) -->
      <l-polyline
        v-if="actualWalkingPath.length > 0 && (showMultimodal || showTransfer)"
        :lat-lngs="actualWalkingPath"
        :color="walkLineColor"
        :weight="4"
        :opacity="0.9"
        :dash-array="'1, 9'"
        line-cap="round"
      />

      <!-- Segment autobuz 1 (albastru) -->
      <l-polyline
        v-if="walkingPath.length > 0 && (showMultimodal || showTransfer)"
        :lat-lngs="walkingPath"
        color="#ffffff"
        :weight="10"
        :opacity="0.95"
        pane="casingPane"
      />
      <l-polyline
        v-if="walkingPath.length > 0 && (showMultimodal || showTransfer)"
        :lat-lngs="walkingPath"
        :color="segment1Color"
        :weight="6"
        :opacity="1"
      />

      <!-- Segment autobuz 2 (verde) -->
      <l-polyline
        v-if="secondWalkingPath.length > 0 && showTransfer"
        :lat-lngs="secondWalkingPath"
        color="#ffffff"
        :weight="10"
        :opacity="0.95"
        pane="casingPane"
      />
      <l-polyline
        v-if="secondWalkingPath.length > 0 && showTransfer"
        :lat-lngs="secondWalkingPath"
        :color="transferData.route2Color"
        :weight="6"
        :opacity="1"
      />

      <!-- Segment autobuz 3 (roșu) -->
      <l-polyline
        v-if="thirdBusPath.length > 0 && showTransfer"
        :lat-lngs="thirdBusPath"
        color="#ffffff"
        :weight="10"
        :opacity="0.95"
        pane="casingPane"
      />
      <l-polyline
        v-if="thirdBusPath.length > 0 && showTransfer"
        :lat-lngs="thirdBusPath"
        :color="transferData.route3Color"
        :weight="6"
        :opacity="1"
      />

      <!-- Mers pe jos: stație coborâre → destinație (roșu) -->
      <l-polyline
        v-if="actualSecondWalkingPath.length > 0 && (showMultimodal || showTransfer)"
        :lat-lngs="actualSecondWalkingPath"
        :color="walkLineColor"
        :weight="4"
        :opacity="0.9"
        :dash-array="'1, 9'"
        line-cap="round"
      />

      <!-- Marker origine plan -->
      <l-marker
        v-if="(showMultimodal || showTransfer) && savedUserLocation"
        :lat-lng="[savedUserLocation.lat, savedUserLocation.lon]"
      >
        <l-icon :icon-size="[28, 28]" :icon-anchor="[14, 14]">
          <div class="trip-pin origin-pin">
            <div class="pin-bubble">
              <svg viewBox="0 0 24 24" fill="none" stroke="white" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" width="12" height="12">
                <circle cx="12" cy="5" r="2.5"/>
                <path d="M9 22V12l-2-4h10l-2 4v10"/>
                <path d="M9 16h6"/>
              </svg>
            </div>
          </div>
        </l-icon>
        <l-popup><strong>{{ multimodalData.startLocation || transferData.startName || t('departureLabel') }}</strong></l-popup>
      </l-marker>

      <!-- Marker stație îmbarcare (albastru) -->
      <l-marker
        v-if="(showMultimodal || showTransfer) && (showTransfer ? transferData.boardingStation : multimodalData.boardingStation)"
        :lat-lng="showTransfer
          ? [transferData.boardingStation!.latitude, transferData.boardingStation!.longitude]
          : [props.allStations.find(s => s.name === multimodalData.boardingStation)?.latitude ?? 0,
             props.allStations.find(s => s.name === multimodalData.boardingStation)?.longitude ?? 0]"
      >
        <l-icon :icon-size="[26, 35]" :icon-anchor="[13, 35]">
          <div class="trip-pin boarding-pin">
            <div class="pin-bubble">
              <svg viewBox="0 0 24 24" fill="white" width="12" height="12">
                <rect x="3" y="7" width="18" height="10" rx="2"/>
                <path d="M3 11h18" stroke="#3b82f6" stroke-width="1.2" fill="none"/>
                <circle cx="7.5" cy="19" r="1.5" fill="white"/>
                <circle cx="16.5" cy="19" r="1.5" fill="white"/>
                <rect x="7" y="17" width="10" height="4" fill="white" rx="1"/>
                <rect x="7" y="4" width="2" height="3" rx="1" fill="white"/>
                <rect x="15" y="4" width="2" height="3" rx="1" fill="white"/>
              </svg>
            </div>
            <div class="pin-tail boarding-tail"></div>
          </div>
        </l-icon>
        <l-popup>
          <strong style="color:#3b82f6">{{ t('boarding') }}</strong><br>
          {{ showTransfer ? transferData.boardingStation?.name : multimodalData.boardingStation }}
        </l-popup>
      </l-marker>

      <!-- Marker stație transfer (distinct, portocaliu) -->
      <l-marker
        v-if="showTransfer && transferData.transferStation"
        :lat-lng="[transferData.transferStation.latitude, transferData.transferStation.longitude]"
      >
        <l-icon :icon-size="[36, 36]" :icon-anchor="[18, 18]">
          <div class="trip-pin transfer-pin">
            <div class="pin-bubble">
              <svg viewBox="0 0 24 24" fill="none" stroke="white" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" width="14" height="14">
                <path d="M7 16V4l-4 4M17 8v12l4-4"/>
              </svg>
            </div>
          </div>
        </l-icon>
        <l-popup>
          <strong style="color:#f97316">{{ t('transferLabel') }}</strong><br>
          {{ transferData.transferStation.name }}
        </l-popup>
      </l-marker>

      <!-- Marker stație al doilea transfer (aceeași iconiță) -->
      <l-marker
        v-if="showTransfer && transferData.transferStation2"
        :lat-lng="[transferData.transferStation2.latitude, transferData.transferStation2.longitude]"
      >
        <l-icon :icon-size="[36, 36]" :icon-anchor="[18, 18]">
          <div class="trip-pin transfer-pin secondary-transfer-pin">
            <div class="pin-bubble">
              <svg viewBox="0 0 24 24" fill="none" stroke="white" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" width="14" height="14">
                <path d="M7 16V4l-4 4M17 8v12l4-4"/>
              </svg>
            </div>
          </div>
        </l-icon>
        <l-popup>
          <strong style="color:#f97316">{{ t('transferLabel2') }}</strong><br>
          {{ transferData.transferStation2.name }}
        </l-popup>
      </l-marker>

      <!-- Marker stație coborâre (verde) -->
      <l-marker
        v-if="(showMultimodal || showTransfer) && (showTransfer ? transferData.alightingStation : multimodalData.alightingStation)"
        :lat-lng="showTransfer
          ? [transferData.alightingStation!.latitude, transferData.alightingStation!.longitude]
          : [props.allStations.find(s => s.name === multimodalData.alightingStation)?.latitude ?? 0,
             props.allStations.find(s => s.name === multimodalData.alightingStation)?.longitude ?? 0]"
      >
        <l-icon :icon-size="[26, 35]" :icon-anchor="[13, 35]">
          <div class="trip-pin alighting-pin">
            <div class="pin-bubble">
              <svg viewBox="0 0 24 24" fill="none" stroke="white" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round" width="12" height="12">
                <polyline points="20 6 9 17 4 12"/>
              </svg>
            </div>
            <div class="pin-tail alighting-tail"></div>
          </div>
        </l-icon>
        <l-popup>
          <strong style="color:#10b981">{{ t('alighting') }}</strong><br>
          {{ showTransfer ? transferData.alightingStation?.name : multimodalData.alightingStation }}
        </l-popup>
      </l-marker>

      <!-- Marker destinație plan -->
      <l-marker
        v-if="(showMultimodal || showTransfer) && savedDestination"
        :lat-lng="[savedDestination.lat, savedDestination.lon]"
      >
        <l-icon :icon-size="[30, 41]" :icon-anchor="[15, 41]">
          <div class="trip-pin dest-pin">
            <div class="pin-bubble">
              <svg viewBox="0 0 24 24" fill="none" stroke="white" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" width="13" height="13">
                <path d="M4 15s1-1 4-1 5 2 8 2 4-1 4-1V3s-1 1-4 1-5-2-8-2-4 1-4 1z"/>
                <line x1="4" y1="22" x2="4" y2="15"/>
              </svg>
            </div>
            <div class="pin-tail dest-tail"></div>
          </div>
        </l-icon>
        <l-popup><strong>{{ savedDestination.name }}</strong></l-popup>
      </l-marker>

      <!-- Autobuzele LIVE sunt gestionate imperativ (watch pe liveBuses) pentru animație smooth -->

    </l-map>

  </div>

</template>



<script setup lang="ts">

import { ref, shallowRef, reactive, computed, onMounted, onActivated, onUnmounted, watch, nextTick, toRef } from 'vue'
import { useRouter, useRoute } from 'vue-router'

import { LMap, LTileLayer, LMarker, LPopup, LPolyline, LIcon } from '@vue-leaflet/vue-leaflet'

import L from 'leaflet'
import { MapPin, Navigation, PanelLeftClose, PanelLeftOpen, Star, X } from 'lucide-vue-next'

import MapControls, { type MapMenuAction } from './map/MapControls.vue'
import MapStatusDock from './map/MapStatusDock.vue'
import StopPopup from './map/StopPopup.vue'
import AccountButton from './map/AccountButton.vue'
import LineFilterChips from './map/LineFilterChips.vue'
import NearbySheet from './map/NearbySheet.vue'
import BusCard from './map/BusCard.vue'
import { loadRoutePath, useRouteLayer } from '@/composables/useRouteLayer'
import { useBusSelection } from '@/composables/useBusSelection'
import { useTimetableBuses } from '@/composables/useTimetableBuses'
import { busCardModel, remainingEta, updatedText } from '@/utils/busCard'
import { NO_INSETS, tripFitPadding, type Insets } from '@/utils/mapCamera'
import { useMediaQuery, PHONE_QUERY } from '@/composables/useMediaQuery'
import { useHomeLocation } from '@/composables/useHomeLocation'
import { useFavoriteLines } from '@/composables/useFavoriteLines'
import { filterBuses, type LineFilter } from '@/utils/busFilter'
import { OUT_OF_NETWORK_M } from '@/utils/nearby'
import { SHEET_COLLAPSED_PX, SHEET_HALF_PX, type SheetSnap } from '@/utils/sheetSnap'
import EnhancedSearch from './EnhancedSearch.vue'
import WalkingDirections from './WalkingDirections.vue'
import MultimodalDirections from './MultimodalDirections.vue'
import TransferRoute from './TransferRoute.vue'
import NearbyStationsPanel from './NearbyStationsPanel.vue'
import AlternativeRoutesPanel from './AlternativeRoutesPanel.vue'
import TripHistory from './TripHistory.vue'
import apiService, { type Station } from '@/services/apiService'
import type { PlanResult } from './Sidebar.vue'
import { useNotifications, checkBusNotifications } from '@/composables/useNotifications'
import { authService } from '@/services/adminService'
import { useDarkMode } from '@/composables/useDarkMode'
import { tripHistoryService, type TripHistoryItem } from '@/services/tripHistoryService'
import { useLanguage } from '@/composables/useLanguage'
import { reverseGeocode } from '@/services/geocodingService'
import { useFavorites } from '@/composables/useFavorites'
import type { BusLocation, StationEta } from '@/types/bus'
import { computeStationEtas, isStaleBus, selectVisibleBuses, timestampToMs } from '@/utils/liveBuses'
import { escapeHtml } from '@/utils/busPopup'
import { busCountKey, DELAYED_AFTER_SECONDS, deriveLiveStatus, formatAge } from '@/utils/mapStatus'
import { useApiHealth } from '@/composables/useApiHealth'
import { useLiveBusesStore } from '@/stores/liveBuses'
import { throttle } from '@/utils/throttle'
import { haversineKm, findNearestStation, trimShapeToStations } from '@/utils/geo'
import { fetchOsrmRoute } from '@/services/osrmService'
import { buildBusSegmentPath, buildWalkingPath } from '@/services/tripGeometry'
import '@/assets/map-leaflet.css'

const router = useRouter()

// Dark mode
const { isDarkMode, toggleDarkMode } = useDarkMode()
const { currentLanguage, toggleLanguage, t } = useLanguage()

// Navigation functions
const goToFavorites = () => {
  if (!isAuthenticated.value) {
    showToast(t('loginRequired'), 'error')
    return
  }
  router.push('/favorites')
}

const goToStatistics = () => {
  router.push('/statistics')
}

const goToTickets = () => {
  router.push('/tickets')
}

const goToSettings = () => {
  router.push('/settings')
}

const goToAdmin = () => {
  router.push('/admin/routes')
}

// User authentication state
const isAuthenticated = ref(false)
const currentUser = ref<{ username: string; role: string } | null>(null)

// Check if user is admin
const isAdmin = computed(() => {
  const user = currentUser.value
  const hasAdminRole = user?.role?.toLowerCase() === 'admin'
  return isAuthenticated.value && hasAdminRole
})

const checkAuthStatus = () => {
  isAuthenticated.value = authService.isAuthenticated()
  currentUser.value = authService.getUser()
}

const handleLogout = () => {
  authService.logout()
  isAuthenticated.value = false
  currentUser.value = null
}

const handleMenuAction = (action: MapMenuAction) => {
  const actions: Record<MapMenuAction, () => void> = {
    favorites: goToFavorites,
    tickets: goToTickets,
    statistics: goToStatistics,
    settings: goToSettings,
    history: () => { showTripHistory.value = !showTripHistory.value },
    admin: goToAdmin,
    login: () => { router.push('/login') },
    logout: handleLogout
  }
  actions[action]()
}

// Notifications
const { 
  enableNotifications, 
  disableNotifications, 
  getNotificationSettings,
  checkNotificationSupport
} = useNotifications()

// Check authentication on mount and periodically
let authCheckIntervalId: ReturnType<typeof setInterval> | null = null

onMounted(() => {
  // Initial auth check
  checkAuthStatus()

  // Check notifications support
  const diagnostics = checkNotificationSupport()
  if (!diagnostics.supported) {
  }

  // Check auth status every 2 seconds to detect login changes
  authCheckIntervalId = setInterval(() => {
    const wasAuthenticated = isAuthenticated.value
    checkAuthStatus()
    if (!wasAuthenticated && isAuthenticated.value) {
    }
  }, 2000)
})

onUnmounted(() => {
  if (authCheckIntervalId !== null) clearInterval(authCheckIntervalId)
})

// Also check when component becomes active (after navigation, keep-alive)
onActivated(() => {
  checkAuthStatus()
  nextTick(() => {
    if (map.value && map.value.leafletObject) {
      map.value.leafletObject.invalidateSize()
    }
  })
})

// Force map refresh when returning to home route (panel closes)
const currentRoute = useRoute()
watch(() => currentRoute.path, (newPath) => {
  if (newPath === '/') {
    nextTick(() => {
      if (map.value?.leafletObject) {
        map.value.leafletObject.invalidateSize()
        // Re-attach bus layer if it was detached
        if (!busLayerAdded && !showMultimodal.value && !showTransfer.value) {
          busLayerGroup.addTo(map.value.leafletObject)
          busLayerAdded = true
        }
      }
    })
  }
})

// Am scos 'leaflet/dist/leaflet.css' de aici, deoarece este deja în main.ts


// API Base URL

// Props

interface Props {

  stations?: Station[]

  allStations?: Station[]

  routeColor?: string

  selectedRouteId?: number | null

  tripPlan?: PlanResult | null

  stationsStatus?: 'loading' | 'ready' | 'error'

}



const props = withDefaults(defineProps<Props>(), {

  stations: () => [],

  allStations: () => [],

  routeColor: '#2563eb', // Albastru

  selectedRouteId: null,

  tripPlan: null,

  stationsStatus: 'ready'

})

// Emit events
const emit = defineEmits<{
  routeSelected: [routeId: number, stations: Station[]]
  sidebarToggle: [visible: boolean]
  pinSetOrigin: [location: { lat: number; lon: number; name: string }]
  pinSetDestination: [location: { lat: number; lon: number; name: string }]
  openPlanner: []
  retryStations: []
}>()

// State pentru a verifica dacă componenta este gata

const isReady = ref(false)

const map = ref<any>(null)
/** instanța Leaflet, disponibilă după ce harta e gata */
const leaflet = shallowRef<L.Map | null>(null)
const pendingMapCenter = ref<[number, number] | null>(null)
const pendingMapZoom = ref<number>(13)

// State pentru locația utilizatorului
const userLocation = ref<{lat: number, lon: number} | null>(null)

// State pentru adresa selectată
const selectedAddress = ref<{lat: number, lon: number, name: string} | null>(null)

// State pentru pin pe hartă
const pinnedLocation = ref<{lat: number, lon: number, name: string} | null>(null)
const isPinLoading = ref(false)
const { addFavorite } = useFavorites()

// State pentru direcții de mers pe jos (primul traseu: de la user la stația de urcare)
const showDirections = ref(false)
const walkingStart = ref<{lat: number, lon: number, name: string} | null>(null)
const walkingEnd = ref<{lat: number, lon: number, name: string} | null>(null)
const walkingPath = ref<[number, number][]>([])
const snappedStart = ref<{lat: number, lon: number} | null>(null)
const snappedEnd = ref<{lat: number, lon: number} | null>(null)

// State pentru al doilea traseu de mers pe jos (de la stația de coborâre la destinație)
const secondWalkingStart = ref<{lat: number, lon: number, name: string} | null>(null)
const secondWalkingEnd = ref<{lat: number, lon: number, name: string} | null>(null)
const secondWalkingPath = ref<[number, number][]>([])
const thirdBusPath = ref<[number, number][]>([])

// State pentru segmentul de traseu multimodal (doar între stațiile de urcare și coborâre)
const multimodalBusPath = ref<[number, number][]>([])

// State pentru trasee reale de mers pe jos (roșu)
const actualWalkingPath = ref<[number, number][]>([]) // De la user la prima stație
const actualSecondWalkingPath = ref<[number, number][]>([]) // De la ultima stație la destinație

// State pentru traseul complet (ROȘU) - tot drumul de la start la destinație
const completeRoutePath = ref<[number, number][]>([])

// State pentru traseele COMPLETE ale autobuzelor (pentru afișare în verde și albastru)
const completeBusRoute1 = ref<[number, number][]>([]) // Traseul complet al primului autobuz (VERDE)
const completeBusRoute2 = ref<[number, number][]>([]) // Traseul complet al celui de-al doilea autobuz (ALBASTRU)

// Salvăm locația utilizatorului și destinația pentru calculul traseelor
const savedUserLocation = ref<{ lat: number; lon: number } | null>(null)
const savedDestination = ref<{ lat: number; lon: number; name: string } | null>(null)

// State pentru afișarea panelului cu stații apropiate
const showNearbyStations = ref(false)
const notificationFeedback = ref<{ message: string; type: 'success' | 'error' | 'info' } | null>(null)
let notificationFeedbackTimeout: number | null = null

// State pentru rute alternative
const alternativeRoutes = ref<any[]>([])
const showAlternatives = ref(false)
const selectedAlternative = ref<any | null>(null)

// State pentru istoric călătorii
const showTripHistory = ref(false)

const showAllBuses = ref(false)

// Toast notifications
const toastMessage = ref('')
const toastType = ref<'success' | 'error' | 'info'>('success')
let toastTimeout: ReturnType<typeof setTimeout> | null = null

const showToast = (message: string, type: 'success' | 'error' | 'info' = 'success') => {
  toastMessage.value = message
  toastType.value = type
  if (toastTimeout) clearTimeout(toastTimeout)
  toastTimeout = setTimeout(() => { toastMessage.value = '' }, 3000)
}

// Închide traseul afișat: linia, stațiile și estomparea celorlalte autobuze
const closeRouteView = () => {
  routePath.value = []
  if (props.selectedRouteId != null) emit('routeSelected', 0, [])
}

// State pentru afișarea/ascunderea sidebar-ului
const showSidebar = ref(window.innerWidth >= 768)
const tripMode = ref(false)


// State pentru panoul multimodal
const showMultimodal = ref(false)
const multimodalData = ref({
  startLocation: '',
  endLocation: '',
  boardingStation: '',
  alightingStation: '',
  busLine: '',
  busColor: '#3b82f6',
  busStationsList: [] as string[],
  firstWalkDistance: 0,
  firstWalkTime: 0,
  secondWalkDistance: 0,
  secondWalkTime: 0,
  busTime: 0,
  busStationsCount: 0,
  busStartTime: '',
  busEndTime: '',
  departureTime: '',
  arrivalTime: ''
})

// State pentru panoul de traseu cu transfer
const showTransfer = ref(false)
const transferData = ref({
  startName: '',
  endName: '',
  boardingStation: null as Station | null,
  transferStation: null as Station | null,
  transferStation2: null as Station | null,
  alightingStation: null as Station | null,
  route1Number: '',
  route1Color: '#3b82f6',
  route1StationsCount: 0,
  route2Number: '',
  route2Color: '#3b82f6',
  route2StationsCount: 0,
  route3Number: '',
  route3Color: '#dc2626',
  route3StationsCount: 0,
  firstWalkDistance: 0,
  firstWalkTime: 0,
  busTime1: 0,
  busTime2: 0,
  busTime3: 0,
  secondWalkDistance: 0,
  secondWalkTime: 0,
  bus1StartTime: '',
  bus1EndTime: '',
  bus2StartTime: '',
  bus2EndTime: '',
  bus3StartTime: '',
  bus3EndTime: '',
  departureTime: '',
  arrivalTime: ''
})

// Cache pentru stații apropiate
let nearbyStationsCache: any[] = []
let nearbyStationsCacheKey = ''

// Computed pentru a afișa cele mai apropiate 10 stații când utilizatorul își găsește locația
// Optimizat cu cache
const nearbyStations = computed(() => {
  // Doar dacă utilizatorul a activat afișarea și nu e selectat un traseu
  if (!showNearbyStations.value || (props.stations && props.stations.length > 0)) {
    return []
  }
  
  // Trebuie să avem locația utilizatorului
  if (!userLocation.value?.lat || !userLocation.value?.lon) {
    return []
  }
  
  // Cache key bazat pe locația utilizatorului (rotunjit la 4 decimale)
  const cacheKey = `${userLocation.value.lat.toFixed(4)}-${userLocation.value.lon.toFixed(4)}`
  if (cacheKey === nearbyStationsCacheKey && nearbyStationsCache.length > 0) {
    return nearbyStationsCache
  }
  
  const userLat = userLocation.value.lat
  const userLon = userLocation.value.lon
  const allStations = props.allStations || []
  
  // Calculare optimizată - evităm map și folosim for loop
  const stationsWithDistance: Array<typeof allStations[0] & { distance: number }> = []
  
  for (let i = 0; i < allStations.length; i++) {
    const station = allStations[i]
    if (!station || typeof station.latitude !== 'number' || typeof station.longitude !== 'number') {
      continue
    }
    const distance = haversineKm(userLat, userLon, station.latitude, station.longitude)
    stationsWithDistance.push({ ...station, distance })
  }
  
  // Sortăm și luăm primele 10
  stationsWithDistance.sort((a, b) => a.distance - b.distance)
  const result = stationsWithDistance.slice(0, 10)
  
  // Salvăm în cache
  nearbyStationsCache = result
  nearbyStationsCacheKey = cacheKey
  
  return result
})

// Autobuze live: o singură subscripție partajată (stores/liveBuses).
// Sursa e încă Firebase; când trece pe SignalR, MapView nu se schimbă.
const liveBusesStore = useLiveBusesStore()
onMounted(() => liveBusesStore.subscribe())
onUnmounted(() => liveBusesStore.unsubscribe())

// Autobuzul ales: evidențiat, urmărit până când utilizatorul trage harta
const busCardRef = ref<InstanceType<typeof BusCard> | null>(null)
const selection = useBusSelection({
  map: leaflet,
  buses: () => liveBusesStore.buses,
  insets: () => cameraInsets(),
  onLost: () => showToast(t('liveBusGone'), 'info')
})

/** Încadrează o călătorie în porțiunea de hartă neacoperită de panoul cu pașii ei. */
const fitTrip = (bounds: L.LatLngBounds) => {
  const target = leaflet.value
  if (!target) return
  const size = target.getSize()
  target.fitBounds(bounds, tripFitPadding(size.x, size.y, isPhone.value))
}

/** Cât acoperă cardul (sus) și panoul cu bara de jos pe telefon. */
const cameraInsets = (): Insets => {
  if (!isPhone.value) return NO_INSETS
  const card = (busCardRef.value?.$el as HTMLElement | undefined)?.getBoundingClientRect()
  const container = leaflet.value?.getContainer().getBoundingClientRect()
  return {
    ...NO_INSETS,
    top: card?.height && container ? card.bottom - container.top : PHONE_TOP_PX,
    bottom: PHONE_NAV_PX + (nearbySheetVisible.value ? SHEET_COLLAPSED_PX : 0)
  }
}

// ========================
// ECRANUL PRINCIPAL PE TELEFON: filtre, panoul „Lângă tine”, locația
// ========================
const isPhone = useMediaQuery(PHONE_QUERY)
const lineFilter = ref<LineFilter>('all')
const sheetSnap = ref<SheetSnap>('half')

/** Bara de jos și zona de sus (căutare + filtre) care acoperă harta pe telefon. */
const PHONE_NAV_PX = 76
const PHONE_TOP_PX = 126

/** Centrul porțiunii de hartă rămase vizibile. */
const viewCenter = ref({ lat: 45.797, lon: 24.1523 })

// Panourile de călătorie au nevoie de tot ecranul
const nearbySheetVisible = computed(() =>
  isPhone.value && !showDirections.value && !showMultimodal.value && !showTransfer.value &&
  !showAlternatives.value && !showTripHistory.value && !showNearbyStations.value
)

const favoritesFilterActive = computed(() => isPhone.value && lineFilter.value === 'favorites')
const {
  state: favoriteState,
  filterIds: favoriteRouteIds,
  retry: retryFavoriteLines
} = useFavoriteLines(favoritesFilterActive, toRef(() => props.allStations), isAuthenticated)

const selectLineFilter = (filter: LineFilter) => {
  lineFilter.value = filter
  // Explicația unui filtru gol stă în panou, deci îl deschidem dacă e strâns
  if (filter === 'favorites' && sheetSnap.value === 'collapsed') sheetSnap.value = 'half'
}

const userIsNearNetwork = computed(() => {
  const user = userLocation.value
  return !!user && props.allStations.some(
    station => haversineKm(user.lat, user.lon, station.latitude, station.longitude) * 1000 <= OUT_OF_NETWORK_M
  )
})

// Autobuzele afișate pe hartă: în raza utilizatorului, cele de pe ruta selectată mereu incluse.
// Pe telefon „Toate liniile” chiar le arată pe toate, iar celelalte filtre restrâng.
const liveBuses = computed(() => {
  const selectedRouteId = props.selectedRouteId ?? null
  const visible = selectVisibleBuses(liveBusesStore.buses, {
    userLocation: isPhone.value ? null : userLocation.value,
    selectedRouteId,
    showAll: isPhone.value || showAllBuses.value,
  })
  const shown = !isPhone.value ? visible : filterBuses(visible, lineFilter.value, mapFilterContext())
  // autobuzul ales rămâne pe hartă chiar dacă filtrele l-ar ascunde
  const chosen = selection.bus.value
  return chosen && !shown.some(bus => bus.id === chosen.id) ? [...shown, chosen] : shown
})

const mapFilterContext = () => ({
  favoriteRouteIds: favoriteRouteIds.value,
  center: userIsNearNetwork.value ? userLocation.value : viewCenter.value,
  selectedRouteId: props.selectedRouteId ?? null,
})

// ========================
// AUTOBUZE LIVE — markeri imperativi Leaflet
// Când Firebase trimite o poziție nouă → setLatLng direct.
// CSS transition 0.5s face glisarea vizuală. Simplu.
// ========================
const busLayerGroup = L.layerGroup()
const busMarkerInstances = new Map<string, L.Marker>()
let busLayerAdded = false

// Semnătura vizuală a markerului: reconstruim iconița doar când se schimbă ceva vizibil,
// altfel setIcon ar înlocui elementul DOM și ar întrerupe animația de deplasare.
const busIconSignatures = new Map<string, string>()

function busIcon(bus: BusLocation, state: 'normal' | 'highlighted' | 'dimmed' | 'selected', color: string, delayed: boolean): L.DivIcon {
  const label = bus.routeNumber || String(bus.routeId)
  const heading = typeof bus.heading === 'number' ? Math.round(bus.heading / 10) * 10 : null
  const arrow = heading === null ? '' :
    `<svg class="bus-pin__arrow" viewBox="0 0 24 24" aria-hidden="true" style="transform:rotate(${heading}deg)"><path d="M12 3l7 18-7-4-7 4z"/></svg>`
  return L.divIcon({
    className: `bus-marker-animated bus-marker--${state}${delayed ? ' bus-marker--delayed' : ''}`,
    html: `<div class="bus-pin" style="--line:${color}">${arrow}<span>${escapeHtml(label)}</span></div>`,
    iconSize: [0, 0],
    iconAnchor: [0, 0]
  })
}

function renderBusMarkers(buses: BusLocation[]) {
  if (!map.value?.leafletObject) return
  const leafletMap = map.value.leafletObject

  if (!busLayerAdded && !showMultimodal.value && !showTransfer.value) {
    busLayerGroup.addTo(leafletMap)
    busLayerAdded = true
  }

  const currentIds = new Set<string>()
  const activeRouteId = props.selectedRouteId

  for (const bus of buses) {
    currentIds.add(bus.id)
    const isOnSelectedRoute = activeRouteId != null && bus.routeId === activeRouteId
    const isSelected = bus.id === selection.selectedId.value
    const state = isSelected ? 'selected' : isOnSelectedRoute ? 'highlighted' : activeRouteId != null ? 'dimmed' : 'normal'
    const busColor = routeColors.value[bus.routeId] || '#5f6672'
    const delayed = isStaleBus(bus, now.value, DELAYED_AFTER_SECONDS)
    const signature = `${state}|${busColor}|${bus.routeNumber}|${delayed}|${typeof bus.heading === 'number' ? Math.round(bus.heading / 10) : '-'}`
    let marker = busMarkerInstances.get(bus.id)
    const zIndexOffset = isSelected ? 2000 : isOnSelectedRoute ? 1000 : 0

    if (marker) {
      marker.setLatLng([bus.latitude, bus.longitude])
      if (busIconSignatures.get(bus.id) !== signature) {
        marker.setIcon(busIcon(bus, state, busColor, delayed))
        marker.setZIndexOffset(zIndexOffset)
        busIconSignatures.set(bus.id, signature)
      }
    } else {
      marker = L.marker([bus.latitude, bus.longitude], {
        icon: busIcon(bus, state, busColor, delayed),
        zIndexOffset,
        keyboard: true,
        title: `${t('busLine')} ${bus.routeNumber || bus.routeId}`
      })
      const id = bus.id
      marker.on('click', () => selectBus(id))
      marker.on('keypress', event => {
        if ((event as L.LeafletKeyboardEvent).originalEvent.key === 'Enter') selectBus(id)
      })
      marker.addTo(busLayerGroup)
      busMarkerInstances.set(bus.id, marker)
      busIconSignatures.set(bus.id, signature)
    }
    syncBusTip(marker, isSelected ? bus : null)
  }

  for (const [id, marker] of busMarkerInstances) {
    if (!currentIds.has(id)) {
      marker.remove()
      busMarkerInstances.delete(id)
      busIconSignatures.delete(id)
    }
  }
}

watch(liveBuses, (buses) => {
  renderBusMarkers(buses)
}, { deep: true })

watch(() => props.selectedRouteId, (routeId) => {
  if (routeId != null) {
    // Pe telefon strângem panoul ca linia să se vadă
    if (isPhone.value) sheetSnap.value = 'collapsed'
    if (selection.bus.value && selection.bus.value.routeId !== routeId) selection.deselect()
  }
  renderBusMarkers(liveBuses.value)
})

watch(selection.selectedId, () => renderBusMarkers(liveBuses.value))

const selectBus = (id: string) => {
  pinnedLocation.value = null
  if (isPhone.value) sheetSnap.value = 'collapsed'
  selection.select(id)
}

/** Eticheta „Sosește în … în N min” lângă autobuzul ales, doar cu un ETA real și proaspăt. */
function syncBusTip(marker: L.Marker, bus: BusLocation | null) {
  const eta = bus ? remainingEta(bus, Date.now()) : null
  if (!bus || !eta) {
    marker.unbindTooltip()
    return
  }
  const text = escapeHtml(t('liveArrivesAt', '', { stop: bus.nextStationName!, eta }))
  if (marker.getTooltip()) marker.setTooltipContent(text)
  else marker.bindTooltip(text, { permanent: true, direction: 'top', offset: [0, -18], className: 'bus-tip', opacity: 1 })
}

// Toggle vizibilitate: ascunde autobuzele pentru direcții multimodale/transfer/alternative
watch([showMultimodal, showTransfer, showAlternatives], ([multi, transfer, alternatives]) => {
  if (!map.value?.leafletObject) return
  if (multi || transfer || alternatives) {
    selection.deselect()
    busLayerGroup.removeFrom(map.value.leafletObject)
    busLayerAdded = false
  } else {
    busLayerGroup.addTo(map.value.leafletObject)
    busLayerAdded = true
    renderBusMarkers(liveBuses.value)
  }
})

// Popup-urile nu trebuie să intre sub bara de căutare sau sub coloana de butoane
const popupOptions: L.PopupOptions = {
  minWidth: 220,
  maxWidth: 280,
  // pe telefon sus sunt și chip-urile de filtrare
  autoPanPaddingTopLeft: [16, window.innerWidth < 768 ? 130 : 84],
  autoPanPaddingBottomRight: [72, 96]
}

const routeStops = reactive(new Map<number, Station[]>())

/** Stațiile liniei, pentru direcție și „apoi” din card. Un eșec se reîncearcă la următoarea alegere. */
const loadRouteStops = async (routeId: number) => {
  if (routeStops.has(routeId)) return
  try {
    routeStops.set(routeId, await apiService.getRouteStations(routeId))
  } catch {
    // fără lista de stații cardul arată doar următoarea stație
  }
}
watch(() => selection.bus.value?.routeId, routeId => {
  if (routeId != null) void loadRouteStops(routeId)
})

const getStatusLabel = (status: string | undefined): string => {
  switch (status) {
    case 'at_station': return t('atStation')
    case 'approaching': return t('approachingStation')
    case 'departing': return t('departingStation')
    default: return t('inTransit')
  }
}

const busCard = computed(() => {
  const bus = selection.bus.value
  if (!bus) return null
  // „Apoi” doar pentru fluxul Firebase (simulatorul parcurge lista de stații a liniei în ordine)
  const stops = liveBusesStore.source === 'firebase' ? routeStops.get(bus.routeId) ?? [] : []
  const model = busCardModel(bus, secondNow.value, stops)
  const seenAt = timestampToMs(bus.timestamp)
  const direction = model.destination
    ? t('mapTowards', '', { name: model.destination })
    : bus.directionId == null ? '' : bus.directionId === 1 ? t('returnDirection') : t('forwardDirection')
  return {
    line: bus.routeNumber || String(bus.routeId),
    color: routeColors.value[bus.routeId] || '#5f6672',
    routeName: bus.routeName || '',
    direction,
    status: getStatusLabel(bus.status),
    model,
    updated: seenAt === null ? '' : updatedText(seenAt, secondNow.value, currentLanguage.value, t)
  }
})

// Cleanup la unmount
onUnmounted(() => {
  busMarkerInstances.forEach(m => m.remove())
  busMarkerInstances.clear()
  busLayerGroup.clearLayers()
})

// ========================
// MAP READY + CLICK
// ========================

// Apelat când harta Leaflet e complet inițializată
const onMapReady = (mapInstance: any) => {
  // Conturul alb al traseelor stă într-un pane sub liniile colorate (overlayPane = 400)
  if (!mapInstance.getPane('casingPane')) {
    mapInstance.createPane('casingPane').style.zIndex = '390'
  }

  // Cât se schimbă zoom-ul, markerii nu își mai animă separat deplasarea
  const container: HTMLElement = mapInstance.getContainer()
  mapInstance.on('zoomstart', () => container.classList.add('map-zooming'))
  // și la `moveend`: un zoom întrerupt nu mai emite `zoomend`
  mapInstance.on('zoomend moveend', () => requestAnimationFrame(() => container.classList.remove('map-zooming')))
  leaflet.value = mapInstance

  if (pendingMapCenter.value) {
    mapInstance.setView(pendingMapCenter.value, pendingMapZoom.value, { animate: false })
    pendingMapCenter.value = null
  }

  mapInstance.on('moveend', updateViewCenter)
  updateViewCenter()

  mapInstance.on('click', async (e: any) => {
    // cu un autobuz ales, prima apăsare pe hartă doar închide cardul
    if (selection.selectedId.value !== null) {
      selection.deselect()
      return
    }
    const { lat, lng } = e.latlng
    isPinLoading.value = true
    pinnedLocation.value = { lat, lon: lng, name: t('loadingAddress') }
    const address = await reverseGeocode(lat, lng)
    pinnedLocation.value = { lat, lon: lng, name: address }
    isPinLoading.value = false
  })
}


// Centrul hărții: Sibiu (Piața Mare)

const center = ref<[number, number]>([45.7970, 24.1523])

const zoom = ref(13)

// Mapare culori pentru fiecare traseu (încărcat dinamic din API)
const routeColors = ref<Record<number, string>>({})

// Numerele liniilor, pentru eticheta traseului afișat
const routeNumbers = ref<Record<number, string>>({})

// Culorile din cache apar imediat; răspunsul API le actualizează
try {
  const cachedColors = localStorage.getItem('routeColors.v2')
  if (cachedColors) routeColors.value = JSON.parse(cachedColors)
} catch {
  // cache stricat: așteptăm API-ul
}

// Același apel verifică și dacă serverul răspunde
const { state: apiState, hadFailure: apiHadFailure, check: checkApi } = useApiHealth(async () => {
  const routes = await apiService.getRoutes()
  const colors: Record<number, string> = {}
  const numbers: Record<number, string> = {}
  for (const route of routes) {
    if (route.color) colors[route.id] = route.color
    numbers[route.id] = route.routeNumber
  }
  routeColors.value = colors
  routeNumbers.value = numbers
  localStorage.setItem('routeColors.v2', JSON.stringify(colors))
})

// Stațiile vin din HomeView; dacă au eșuat cât serverul era oprit, doar o reîncărcare le aduce
const needsReload = computed(() =>
  apiState.value === 'ok' && apiHadFailure.value && (props.allStations?.length ?? 0) === 0
)
const reloadPage = () => window.location.reload()

onMounted(() => {
  delete (L.Icon.Default.prototype as any)._getIconUrl
  L.Icon.Default.mergeOptions({
    iconRetinaUrl: 'https://unpkg.com/leaflet@1.9.4/dist/images/marker-icon-2x.png',
    iconUrl: 'https://unpkg.com/leaflet@1.9.4/dist/images/marker-icon.png',
    shadowUrl: 'https://unpkg.com/leaflet@1.9.4/dist/images/marker-shadow.png',
  })

  void checkApi()

  // Hartă ready imediat
  setTimeout(() => {
    isReady.value = true
  }, 50)
})

// ========================
// STAREA DATELOR LIVE
// ========================
const now = ref(Date.now())
/** ceasul de o secundă pentru „actualizat acum N s” (markerii rămân pe cel de 5 s) */
const secondNow = ref(Date.now())
let secondTimer: ReturnType<typeof setInterval> | null = null
const online = ref(navigator.onLine)
/** după câteva secunde fără date încetăm să spunem „se conectează” */
const liveSettled = ref(false)
let clockTimer: ReturnType<typeof setInterval> | null = null
let settleTimer: ReturnType<typeof setTimeout> | null = null

const updateOnline = () => {
  online.value = navigator.onLine
  if (online.value && apiState.value === 'down') void checkApi()
}

onMounted(() => {
  clockTimer = setInterval(() => { now.value = Date.now() }, 5000)
  secondTimer = setInterval(() => { if (!document.hidden) secondNow.value = Date.now() }, 1000)
  settleTimer = setTimeout(() => { liveSettled.value = true }, 6000)
  window.addEventListener('online', updateOnline)
  window.addEventListener('offline', updateOnline)
})
onUnmounted(() => {
  if (clockTimer) clearInterval(clockTimer)
  if (secondTimer) clearInterval(secondTimer)
  if (settleTimer) clearTimeout(settleTimer)
  window.removeEventListener('online', updateOnline)
  window.removeEventListener('offline', updateOnline)
})

const liveStatus = computed(() => deriveLiveStatus({
  online: online.value,
  connected: liveBusesStore.connected,
  busCount: liveBusesStore.buses.length,
  newestAt: liveBusesStore.latestPositionAt,
  // `now` bate la 5 s; o poziție mai nouă decât el nu trebuie să pară din viitor
  now: Math.max(now.value, liveBusesStore.latestPositionAt ?? 0),
  settled: liveSettled.value
}))

const hasLivePositions = computed(() => liveStatus.value === 'live' || liveStatus.value === 'delayed')

const busCountText = (count: number) =>
  t(busCountKey(count, currentLanguage.value), '', { count })

const statusText = computed((): { title: string; detail: string } => {
  const latest = liveBusesStore.latestPositionAt
  const lastSeen = latest === null
    ? ''
    : t('mapLastPosition', '', { age: formatAge(now.value - latest, currentLanguage.value) })

  switch (liveStatus.value) {
    case 'live':
    case 'delayed': {
      const routeId = props.selectedRouteId
      let detail = busCountText(liveBusesStore.buses.length)
      const updated = latest === null
        ? ''
        : updatedText(latest, secondNow.value, currentLanguage.value, t)
      if (routeId != null) {
        const line = routeNumbers.value[routeId] ?? String(routeId)
        const onLine = liveBusesStore.buses.filter(bus => bus.routeId === routeId).length
        detail = onLine > 0
          ? t('mapOnLine', '', { line, buses: busCountText(onLine) })
          : t('mapNoneOnLine', '', { line })
      }
      return liveStatus.value === 'live'
        ? { title: t('mapStatusLive'), detail: [updated, detail].filter(Boolean).join(' · ') }
        : { title: t('mapStatusDelayed'), detail: lastSeen }
    }
    case 'stale': return { title: t('mapStatusStale'), detail: lastSeen }
    case 'empty': return { title: t('mapStatusEmpty'), detail: t('mapStatusEmptyDetail') }
    case 'offline': return { title: t('mapStatusOffline'), detail: t('mapStatusOfflineDetail') }
    case 'disconnected': return { title: t('mapStatusDisconnected'), detail: t('mapStatusDisconnectedDetail') }
    default: return { title: t('mapStatusConnecting'), detail: '' }
  }
})

// Vârsta pozițiilor se schimbă și fără evenimente noi: actualizăm markerii și popup-ul deschis
watch(now, () => renderBusMarkers(liveBuses.value))
watch(routeColors, () => renderBusMarkers(liveBuses.value))

// Traseul ales folosește culoarea reală a liniei, ca eticheta și autobuzele
const effectiveRouteColor = computed(() =>
  (props.selectedRouteId != null && routeColors.value[props.selectedRouteId]) || props.routeColor || '#2547c9'
)

const routeLayer = useRouteLayer({
  map: leaflet,
  stations: () => props.stations,
  routeId: () => props.selectedRouteId ?? null,
  color: () => effectiveRouteColor.value,
  visible: () => !showMultimodal.value,
  padding: () => isPhone.value
    ? { topLeft: [32, PHONE_TOP_PX + 64], bottomRight: [32, PHONE_NAV_PX + SHEET_COLLAPSED_PX + 24] }
    : { topLeft: [48, 64], bottomRight: [88, 112] },
  beforeFit: () => selection.stopFollowing()
})
const routePath = routeLayer.path

// Fără poziții live oferim estimări din orar, ca strat separat, oprit implicit
const timetable = useTimetableBuses({
  map: leaflet,
  color: routeId => routeColors.value[routeId] || '#5f6672',
  line: routeId => routeNumbers.value[routeId] ?? '?',
  filter: vehicles => isPhone.value ? filterBuses(vehicles, lineFilter.value, mapFilterContext()) : vehicles,
  selectedRouteId: () => props.selectedRouteId ?? null,
  hidden: () => showMultimodal.value || showTransfer.value || showAlternatives.value,
  t
})

const timetableMode = computed(() => {
  const state = timetable.state.value
  if (showMultimodal.value || showTransfer.value || showAlternatives.value) return 'none'
  if (state === 'on' || state === 'loading' || state === 'failed') return state
  const noLivePositions = liveBusesStore.buses.length === 0 &&
    ['stale', 'empty', 'disconnected'].includes(liveStatus.value)
  // fără lista liniilor nu am ști ce numere să scriem pe insigne
  const linesKnown = Object.keys(routeNumbers.value).length > 0
  return state === 'off' && noLivePositions && linesKnown && apiState.value !== 'down' ? 'offer' : 'none'
})

const toggleTimetable = () => {
  if (timetable.state.value === 'off') void timetable.enable()
  else timetable.disable()
}

// Pozițiile live și cele estimate nu stau niciodată amestecate pe hartă
watch(hasLivePositions, live => {
  if (!live || (timetable.state.value !== 'on' && timetable.state.value !== 'loading')) return
  timetable.disable()
  showToast(t('liveTimetableEnded'), 'info')
})

const shownRoute = computed(() => {
  if (routePath.value.length === 0 || showMultimodal.value || showTransfer.value) return null
  const id = props.selectedRouteId
  return {
    label: id == null ? t('mapRoute') : routeNumbers.value[id] ?? String(id),
    color: effectiveRouteColor.value
  }
})

// Watch pentru monitorizarea autobuzelor și trimiterea notificărilor.
// Throttle (nu debounce): pozițiile vin la ~500 ms, deci un debounce de 3 s nu ar rula niciodată.
// Rulează cel mult o dată la 3 s, cu un apel final pe ultimele date.
let cachedMonitoredStation: Station | null = null
let cachedMonitoredStationId: number | null = null

const checkArrivalNotifications = throttle((buses: BusLocation[]) => {
  const notificationSettings = getNotificationSettings()
  
  if (!notificationSettings.enabled || !notificationSettings.stationId) {
    cachedMonitoredStation = null
    cachedMonitoredStationId = null
    return
  }
  
  // Cache pentru stația monitorizată
  if (cachedMonitoredStationId !== notificationSettings.stationId) {
    cachedMonitoredStation = props.allStations?.find(
      s => s.id === notificationSettings.stationId
    ) || null
    cachedMonitoredStationId = notificationSettings.stationId
  }
  
  if (cachedMonitoredStation && buses.length > 0) {
    // Conversie eficientă - reutilizăm obiectele dacă sunt deja în format corect
    const busLocations = buses.map(bus => ({
      id: bus.id,
      latitude: bus.latitude,
      longitude: bus.longitude,
      routeId: bus.routeId,
      speed: bus.speed,
      occupancy: (bus as any).occupancy
    }))
    
    checkBusNotifications(busLocations, cachedMonitoredStation)
  }
}, 3000)

// Alertele urmăresc toate autobuzele, nu doar cele lăsate de filtrele hărții
watch(() => liveBusesStore.buses, buses => checkArrivalNotifications(buses))
onUnmounted(() => checkArrivalNotifications.cancel())

const mapOptions = {

  // butoanele de zoom sunt în coloana de comenzi (MapControls)
  zoomControl: false,

  attributionControl: true

}



const attribution = '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>'

// Hartă de bază: tile-urile OpenStreetMap, estompate prin filtru CSS (vezi .map-tiles)
// ca să nu concureze cu liniile și autobuzele. Pe dark, filtrul le inversează.
const tileUrl = 'https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png'

// Mersul pe jos e desenat punctat în culoarea textului; autobuzele în culoarea liniei
const walkLineColor = computed(() => isDarkMode.value ? '#f1efea' : '#16181d')
const segment1Color = computed(() => showTransfer.value ? transferData.value.route1Color : multimodalData.value.busColor)



// ---- Harta vizibilă pe telefon e între filtre și panoul de jos ----
function updateViewCenter() {
  const leaflet = map.value?.leafletObject
  if (!leaflet) return
  const size = leaflet.getSize()
  const offset = isPhone.value ? (PHONE_NAV_PX + SHEET_HALF_PX - PHONE_TOP_PX) / 2 : 0
  const point = leaflet.containerPointToLatLng([size.x / 2, size.y / 2 - offset])
  viewCenter.value = { lat: point.lat, lon: point.lng }
}

/** Centrul de cerut hărții ca punctul să apară deasupra panoului, nu sub el. */
function aboveSheet(lat: number, lon: number, atZoom: number): [number, number] {
  const leaflet = map.value?.leafletObject
  if (!leaflet || !nearbySheetVisible.value) return [lat, lon]
  const covered = sheetSnap.value === 'collapsed' ? SHEET_COLLAPSED_PX : SHEET_HALF_PX
  const point = leaflet.project([lat, lon], atZoom)
  point.y += (PHONE_NAV_PX + covered - PHONE_TOP_PX) / 2
  const target = leaflet.unproject(point, atZoom)
  return [target.lat, target.lng]
}

// Metodă pentru a centra harta pe o anumită locație

const centerMap = (lat: number, lon: number, newZoom: number = 15) => {

  selection.stopFollowing()

  const target = aboveSheet(lat, lon, newZoom)

  center.value = target

  zoom.value = newZoom

  pendingMapCenter.value = target
  pendingMapZoom.value = newZoom

  if (map.value?.leafletObject) {
    map.value.leafletObject.setView(target, newZoom, { animate: true })
    pendingMapCenter.value = null
  }

}

// ========== PIN ACTIONS ==========

const pinNavigateHere = () => {
  if (!pinnedLocation.value) return
  const dest = { lat: pinnedLocation.value.lat, lon: pinnedLocation.value.lon, name: pinnedLocation.value.name }
  pinnedLocation.value = null
  emit('pinSetDestination', dest)
}

const pinSearchFrom = () => {
  if (!pinnedLocation.value) return
  const loc = { lat: pinnedLocation.value.lat, lon: pinnedLocation.value.lon, name: pinnedLocation.value.name }
  pinnedLocation.value = null
  emit('pinSetOrigin', loc)
}

const pinAddFavorite = async () => {
  if (!pinnedLocation.value) return
  if (!isAuthenticated.value) {
    showToast(t('loginRequired'), 'error')
    return
  }
  const result = await addFavorite({
    name: pinnedLocation.value.name,
    address: pinnedLocation.value.name,
    lat: pinnedLocation.value.lat,
    lon: pinnedLocation.value.lon,
    type: 'custom',
    icon: 'pin'
  })
  if (result) {
    showToast(t('addedToFavorites'), 'success')
  }
  pinnedLocation.value = null
}

const pinClose = () => {
  pinnedLocation.value = null
}

// Handler pentru locația găsită de LocationButton
const handleLocationFound = (lat: number, lon: number) => {
  userLocation.value = { lat, lon }
  // Pe telefon stațiile apropiate sunt deja în panoul de jos, deci rămânem puțin mai depărtați
  const locationZoom = isPhone.value ? 16 : 18
  centerMap(lat, lon, locationZoom)

  // Reaplică centrul după ce markerul și layout-ul sunt actualizate.
  nextTick(() => {
    window.setTimeout(() => {
      centerMap(lat, lon, locationZoom)
    }, 200)
  })

  // Activează automat panelul cu stații apropiate
  if (!isPhone.value) showNearbyStations.value = true
}

/** O locație aflată fără să fie cerută mută harta doar dacă nu strică ce privește utilizatorul. */
const applySilentLocation = (lat: number, lon: number) => {
  userLocation.value = { lat, lon }
  const inSibiu = haversineKm(lat, lon, 45.797, 24.1523) < 15
  const busy = pinnedLocation.value || selectedAddress.value || props.selectedRouteId != null || props.tripPlan
  if (inSibiu && !busy) centerMap(lat, lon, 16)
}

const { locating, problem: locationProblem, locate, locateIfAllowed } =
  useHomeLocation(handleLocationFound, applySilentLocation)
onMounted(() => {
  if (isPhone.value) void locateIfAllowed()
})

// Handler pentru stația selectată din EnhancedSearch
const handleStationSelected = (station: Station) => {
  pinnedLocation.value = null
  sheetSnap.value = 'collapsed'
  centerMap(station.latitude, station.longitude, 16)
}

const handleStationNotificationRequested = async (station: Station) => {
  centerMap(station.latitude, station.longitude, 17)
  showNearbyStations.value = true
  await handleNotificationToggle({ stationId: station.id })
}

// Handler pentru adresa selectată
const handleAddressSelected = (location: { lat: number; lon: number; name: string }) => {
  selectedAddress.value = location
  sheetSnap.value = 'collapsed'
  pinnedLocation.value = null
  centerMap(location.lat, location.lon, 15)
}

const showAddressLocation = (location: { lat: number; lon: number; name: string }) => {
  sheetSnap.value = 'collapsed'
  pinnedLocation.value = { lat: location.lat, lon: location.lon, name: location.name }
  centerMap(location.lat, location.lon, 17)
}

// Handler pentru cerere direcții de mers pe jos
const handleWalkingDirectionsRequested = (
  start: { lat: number; lon: number; name: string },
  end: Station
) => {
  walkingStart.value = start
  walkingEnd.value = {
    lat: end.latitude,
    lon: end.longitude,
    name: end.name
  }
  showDirections.value = true
  selection.stopFollowing()
  
  // Centrează harta să includă ambele puncte
  const bounds = L.latLngBounds(
    [start.lat, start.lon],
    [end.latitude, end.longitude]
  )
  
  if (map.value?.leafletObject) {
    fitTrip(bounds)
  }
}

// Handler când traseul de mers pe jos este calculat
const handleWalkingRouteCalculated = (geometry: [number, number][]) => {
  walkingPath.value = geometry
}

// Handler pentru coordonatele snapped
const handleSnappedCoordinates = (
  start: {lat: number, lon: number},
  end: {lat: number, lon: number}
) => {
  snappedStart.value = start
  snappedEnd.value = end
}

// Calculează ambele trasee de mers pe jos (la stația de urcare și de la stația de coborâre)
const calculateBothWalkingRoutes = async (
  userLoc: { lat: number; lon: number },
  startStation: typeof props.allStations[0],
  endStation: typeof props.allStations[0],
  destination: { lat: number; lon: number; name: string }
) => {
  const [first, second] = await Promise.all([
    fetchOsrmRoute('foot', [userLoc, { lat: startStation.latitude, lon: startStation.longitude }]),
    fetchOsrmRoute('foot', [{ lat: endStation.latitude, lon: endStation.longitude }, destination])
  ])
  if (first) walkingPath.value = first.path
  if (second) secondWalkingPath.value = second.path

  return {
    firstDistance: first?.distance ?? 0,
    firstTime: first ? Math.ceil(first.duration / 60) : 0,
    secondDistance: second?.distance ?? 0,
    secondTime: second ? Math.ceil(second.duration / 60) : 0
  }
}

// Găsește un traseu de autobuz care conectează două stații
const findConnectingRoute = async (startStation: typeof props.allStations[0], endStation: typeof props.allStations[0]) => {
  try {
    // Obține toate traseele
    const routes = await apiService.getRoutes()
    
    
    // Cache pentru stațiile fiecărei rute
    const routeStationsCache: Map<number, any[]> = new Map()
    
    // 1. DIRECT ROUTE: verifică dacă există rută directă
    for (const route of routes) {
      const stations = await apiService.getRouteStations(route.id)
      routeStationsCache.set(route.id, stations)
      
      const startIndex = stations.findIndex(s => s.id === startStation.id)
      const endIndex = stations.findIndex(s => s.id === endStation.id)
      
      if (startIndex !== -1 && endIndex !== -1 && startIndex !== endIndex) {
        return { type: 'direct', route1: route, stations1: stations }
      }
    }
    
    
    // 2. TRANSFER ROUTE: găsim rute cu transfer
    const routesWithStart = routes.filter(r => {
      const stations = routeStationsCache.get(r.id) || []
      return stations.some(s => s.id === startStation.id)
    })
    
    const routesWithEnd = routes.filter(r => {
      const stations = routeStationsCache.get(r.id) || []
      return stations.some(s => s.id === endStation.id)
    })
    
    
    // Căutăm stații comune (transfer points)
    for (const route1 of routesWithStart) {
      const stations1 = routeStationsCache.get(route1.id) || []
      
      for (const route2 of routesWithEnd) {
        if (route1.id === route2.id) continue
        
        const stations2 = routeStationsCache.get(route2.id) || []
        
        // Găsim stații comune
        const commonStations = stations1.filter(s1 => 
          stations2.some(s2 => s2.id === s1.id)
        )
        
        if (commonStations.length > 0) {
          const transferStation = commonStations[0]
          
          return {
            type: 'transfer',
            route1: route1,
            route2: route2,
            transferStation: transferStation,
            stations1: stations1,
            stations2: stations2
          }
        }
      }
    }
    
    return null
  } catch {
    return null
  }
}

// Fetch alternative routes - CALCULARE LOCALĂ (nu depinde de backend)
const fetchAlternativeRoutes = async (startStationId: number, endStationId: number) => {
  try {
    // 1) Încearcă mai întâi algoritmul backend (Dijkstra)
    try {
      const backendAlternatives = await apiService.calculateRouteAlternatives(startStationId, endStationId)
      if (Array.isArray(backendAlternatives) && backendAlternatives.length > 0) {
        return backendAlternatives
          .sort((a, b) => (a.totalDuration ?? 0) - (b.totalDuration ?? 0))
          .slice(0, 3)
          .map((route, idx) => ({
            ...route,
            routeRank: route.routeRank ?? idx + 1,
            routeCategory: route.routeCategory || (
              idx === 0
                ? t('fastest')
                : route.routeType === 'direct'
                  ? t('noTransfer')
                  : ''
            )
          }))
      }
    } catch {
      // Fallback local dacă endpoint-ul nu este disponibil.
    }

    // 2) Fallback local (estimare simplificată)
    
    const routes = await apiService.getRoutes()
    const alternatives: any[] = []
    
    // Cache pentru stațiile fiecărei rute
    const routeStationsCache: Map<number, any[]> = new Map()
    
    // Preîncarcă toate stațiile pentru fiecare rută
    for (const route of routes) {
      const stations = await apiService.getRouteStations(route.id)
      routeStationsCache.set(route.id, stations)
    }
    
    // 1. Găsește toate rutele DIRECTE
    for (const route of routes) {
      const stations = routeStationsCache.get(route.id) || []
      const startIndex = stations.findIndex((s: any) => s.id === startStationId)
      const endIndex = stations.findIndex((s: any) => s.id === endStationId)
      
      if (startIndex !== -1 && endIndex !== -1 && startIndex !== endIndex) {
        const stationCount = Math.abs(endIndex - startIndex)
        const estimatedTime = stationCount * 3 // 3 min per station
        
        alternatives.push({
          routeId: route.id,
          routeNumber: route.routeNumber,
          routeType: 'direct',
          totalDuration: estimatedTime,
          segments: [{
            type: 'bus',
            routeNumber: route.routeNumber,
            color: route.color,
            startStation: stations[startIndex],
            endStation: stations[endIndex],
            stationCount: stationCount,
            duration: estimatedTime
          }]
        })
      }
    }
    
    // 2. Găsește rute cu TRANSFER (doar primele 2 pentru performanță)
    const routesWithStart = routes.filter(r => {
      const stations = routeStationsCache.get(r.id) || []
      return stations.some((s: any) => s.id === startStationId)
    })
    
    const routesWithEnd = routes.filter(r => {
      const stations = routeStationsCache.get(r.id) || []
      return stations.some((s: any) => s.id === endStationId)
    })
    
    let transferCount = 0
    for (const route1 of routesWithStart) {
      if (transferCount >= 2) break
      
      const stations1 = routeStationsCache.get(route1.id) || []
      
      for (const route2 of routesWithEnd) {
        if (route1.id === route2.id || transferCount >= 2) continue
        
        const stations2 = routeStationsCache.get(route2.id) || []
        const commonStations = stations1.filter((s1: any) => 
          stations2.some((s2: any) => s2.id === s1.id)
        )
        
        if (commonStations.length > 0) {
          const transferStation = commonStations[0]
          const startIdx1 = stations1.findIndex((s: any) => s.id === startStationId)
          const transferIdx1 = stations1.findIndex((s: any) => s.id === transferStation.id)
          const transferIdx2 = stations2.findIndex((s: any) => s.id === transferStation.id)
          const endIdx2 = stations2.findIndex((s: any) => s.id === endStationId)
          
          const count1 = Math.abs(transferIdx1 - startIdx1)
          const count2 = Math.abs(endIdx2 - transferIdx2)
          const time1 = count1 * 3
          const time2 = count2 * 3
          const totalTime = time1 + time2 + 5 // +5 min transfer
          
          alternatives.push({
            routeId: `${route1.id}-${route2.id}`,
            routeNumber: `${route1.routeNumber} → ${route2.routeNumber}`,
            routeType: 'transfer',
            totalDuration: totalTime,
            segments: [
              {
                type: 'bus',
                routeNumber: route1.routeNumber,
                color: route1.color,
                startStation: stations1[startIdx1],
                endStation: transferStation,
                stationCount: count1,
                duration: time1
              },
              {
                type: 'transfer',
                station: transferStation,
                duration: 5
              },
              {
                type: 'bus',
                routeNumber: route2.routeNumber,
                color: route2.color,
                startStation: transferStation,
                endStation: stations2[endIdx2],
                stationCount: count2,
                duration: time2
              }
            ]
          })
          
          transferCount++
        }
      }
    }
    
    // 3. Sortează după durată și atribuie categorii
    alternatives.sort((a, b) => a.totalDuration - b.totalDuration)
    
    if (alternatives.length > 0) {
      alternatives[0].routeCategory = 'fastest'
      if (alternatives.length > 1) {
        alternatives[alternatives.length - 1].routeCategory = 'scenic'
      }
    }
    
    // Atribuie rank final
    alternatives.forEach((alt, idx) => {
      alt.routeRank = idx + 1
    })
    
    return alternatives.slice(0, 3) // Max 3 rute
  } catch {
    return []
  }
}

// Handler pentru selectarea unei rute alternative
const handleAlternativeRouteSelected = async (route: any) => {
  selectedAlternative.value = route
  showAlternatives.value = false
  
  // Salvează călătoria în istoric
  saveTripToHistory(route)
  
  // Curățăm traseele anterioare
  walkingPath.value = []
  secondWalkingPath.value = []
  thirdBusPath.value = []
  multimodalBusPath.value = []
  actualWalkingPath.value = []
  actualSecondWalkingPath.value = []
  completeRoutePath.value = []
  completeBusRoute1.value = []
  completeBusRoute2.value = []
  
  if (!route.segments || route.segments.length === 0) {
    return
  }
  
  const busSegments = route.segments.filter((s: any) => s.type === 'bus')
  
  if (busSegments.length === 0) {
    // Walk-only route selected
    if (route.routeType === 'walk-only' && savedUserLocation.value && savedDestination.value) {
      actualWalkingPath.value = await buildWalkingPath(savedUserLocation.value, savedDestination.value)

      const walkSeg = route.segments[0]
      multimodalData.value = {
        startLocation: t('yourLocation'),
        endLocation: savedDestination.value.name,
        boardingStation: '',
        alightingStation: '',
        busLine: '',
        busColor: '',
        busStationsList: [],
        firstWalkDistance: walkSeg?.distance || 0,
        firstWalkTime: walkSeg?.duration || 0,
        secondWalkDistance: 0,
        secondWalkTime: 0,
        busTime: 0,
        busStationsCount: 0,
        busStartTime: '',
        busEndTime: '',
        departureTime: '',
        arrivalTime: ''
      }

      showMultimodal.value = true
      showTransfer.value = false

      if (actualWalkingPath.value.length > 0) {
        const bounds = L.latLngBounds(actualWalkingPath.value)
        fitTrip(bounds)
      }
    }
    return
  }
  
  // Verificăm dacă e rută directă sau cu transfer
  if (busSegments.length === 1) {
    // RUTĂ DIRECTĂ
    const segment = busSegments[0]
    
    try {
      // Găsim ID-ul rutei din backend
      const routes = await apiService.getRoutes()
      const foundRoute = routes.find(r => r.routeNumber === segment.routeNumber)
      
      if (!foundRoute) {
        return
      }
      
      // Segmentul de autobuz (doar partea parcursă), GTFS sau OSRM ca rezervă
      const busPart = await buildBusSegmentPath(foundRoute.id, segment.startStation, segment.endStation)

      // Traseele de mers pe jos, dacă avem locația salvată
      if (savedUserLocation.value && savedDestination.value) {
        actualWalkingPath.value = await buildWalkingPath(savedUserLocation.value, { lat: segment.startStation.latitude, lon: segment.startStation.longitude })
        actualSecondWalkingPath.value = await buildWalkingPath({ lat: segment.endStation.latitude, lon: segment.endStation.longitude }, savedDestination.value)
      }

      // Construiește traseul COMPLET (ROȘU): mers pe jos + autobuz + mers pe jos
      completeRoutePath.value = [
        ...actualWalkingPath.value,
        ...busPart,
        ...actualSecondWalkingPath.value
      ]
      
      // Setăm segmentul de autobuz (doar între stațiile de urcare și coborâre)
      walkingPath.value = busPart

      // Afișăm panelul cu detalii
      multimodalData.value = {
        startLocation: t('yourLocation'),
        endLocation: t('theDestination'),
        boardingStation: segment.startStation.name,
        alightingStation: segment.endStation.name,
        busLine: segment.routeNumber,
        busColor: segment.color || '#3b82f6',
        busStationsList: [segment.startStation.name, segment.endStation.name],
        firstWalkDistance: 0,
        firstWalkTime: 0,
        secondWalkDistance: 0,
        secondWalkTime: 0,
        busTime: segment.duration || 0,
        busStationsCount: segment.stationCount || 0,
        busStartTime: segment.startTime || '',
        busEndTime: segment.endTime || '',
        departureTime: route.departureTime || '',
        arrivalTime: route.arrivalTime || ''
      }

      showMultimodal.value = true
      
      // Centrează harta pe traseu complet
      if (completeRoutePath.value.length > 0) {
        const bounds = L.latLngBounds(completeRoutePath.value)
        fitTrip(bounds)
      }
      
    } catch {
    }
    
  } else if (busSegments.length >= 2) {
    // RUTĂ CU TRANSFER (2 sau 3 autobuze)
    const segment1 = busSegments[0]
    const segment2 = busSegments[1]
    const segment3 = busSegments[2] || null
    const transferSegment = route.segments.find((s: any) => s.type === 'transfer')

    const buildBusPart = async (busSegment: any): Promise<[number, number][]> => {
      const routes = await apiService.getRoutes()
      const foundRoute = routes.find(r => r.routeNumber === busSegment.routeNumber)
      if (!foundRoute) return []
      return buildBusSegmentPath(foundRoute.id, busSegment.startStation, busSegment.endStation)
    }

    try {
      const busPart1 = await buildBusPart(segment1)
      const busPart2 = await buildBusPart(segment2)
      const busPart3 = segment3 ? await buildBusPart(segment3) : []

      // Calculăm traseele de mers pe jos
      if (savedUserLocation.value && savedDestination.value) {
        const lastSegmentEnd = segment3 ? segment3.endStation : segment2.endStation
        actualWalkingPath.value = await buildWalkingPath(savedUserLocation.value, { lat: segment1.startStation.latitude, lon: segment1.startStation.longitude })
        actualSecondWalkingPath.value = await buildWalkingPath({ lat: lastSegmentEnd.latitude, lon: lastSegmentEnd.longitude }, savedDestination.value)
      }

      // Construiește traseul COMPLET
      completeRoutePath.value = [
        ...actualWalkingPath.value,
        ...busPart1,
        ...busPart2,
        ...busPart3,
        ...actualSecondWalkingPath.value
      ]

      // Setăm segmentele pe hartă
      walkingPath.value = busPart1
      secondWalkingPath.value = busPart2
      thirdBusPath.value = busPart3

      const firstTransferStation = transferSegment?.station || segment1.endStation
      const secondTransferStation = segment3 ? segment2.endStation : null
      const finalSegment = segment3 || segment2

      transferData.value = {
        startName: t('yourLocation'),
        endName: t('theDestination'),
        boardingStation: segment1.startStation,
        transferStation: firstTransferStation,
        transferStation2: secondTransferStation,
        alightingStation: finalSegment.endStation,
        route1Number: segment1.routeNumber,
        route1Color: segment1.color || '#3b82f6',
        route1StationsCount: segment1.stationCount || 0,
        route2Number: segment2.routeNumber,
        route2Color: segment2.color || '#10b981',
        route2StationsCount: segment2.stationCount || 0,
        route3Number: segment3?.routeNumber || '',
        route3Color: segment3?.color || '#dc2626',
        route3StationsCount: segment3?.stationCount || 0,
        firstWalkDistance: 0,
        firstWalkTime: 0,
        busTime1: segment1.duration || 0,
        busTime2: segment2.duration || 0,
        busTime3: segment3?.duration || 0,
        secondWalkDistance: 0,
        secondWalkTime: 0,
        bus1StartTime: segment1.startTime || '',
        bus1EndTime: segment1.endTime || '',
        bus2StartTime: segment2.startTime || '',
        bus2EndTime: segment2.endTime || '',
        bus3StartTime: segment3?.startTime || '',
        bus3EndTime: segment3?.endTime || '',
        departureTime: route.departureTime || '',
        arrivalTime: route.arrivalTime || ''
      }

      showTransfer.value = true
      showMultimodal.value = false

      if (completeRoutePath.value.length > 0) {
        const bounds = L.latLngBounds(completeRoutePath.value)
        fitTrip(bounds)
      }
    } catch {
    }
  }
}

// Handler pentru traseu multimodal (mers pe jos + autobuz + mers pe jos)
const handleMultimodalRouteRequested = async (
  userLoc: { lat: number; lon: number; name?: string },
  destination: { lat: number; lon: number; name: string }
) => {
  
  // Salvăm locația și destinația pentru calculul ulterior
  savedUserLocation.value = userLoc
  savedDestination.value = destination
  
  // 1. Găsește stația cea mai apropiată de utilizator
  const startStation = findNearestStation(userLoc.lat, userLoc.lon, props.allStations)
  if (!startStation) {
    return
  }
  
  // 2. Găsește stația cea mai apropiată de destinație
  const endStation = findNearestStation(destination.lat, destination.lon, props.allStations)
  if (!endStation) {
    return
  }
  
  
  // 2.5. Fetch alternative routes - ÎNTOTDEAUNA
  const alternatives = await fetchAlternativeRoutes(startStation.id, endStation.id)

  // Calculate direct walking distance and time
  const directWalkDistanceKm = haversineKm(userLoc.lat, userLoc.lon, destination.lat, destination.lon)
  const directWalkTimeMin = Math.round((directWalkDistanceKm / 5) * 60) // 5 km/h walking speed

  // Add walking-only option when distance is walkable (< 3km ~36min)
  // or when it's faster than the best bus alternative
  const fastestBusTime = alternatives.length > 0 ? alternatives[0].totalDuration : Infinity
  if (directWalkDistanceKm < 3 || directWalkTimeMin <= fastestBusTime) {
    const walkOption = {
      routeId: 'walk-only',
      routeNumber: '',
      routeType: 'walk-only',
      totalDuration: directWalkTimeMin,
      routeRank: 0,
      routeCategory: directWalkTimeMin <= fastestBusTime ? t('walkDirectly') : '',
      segments: [{
        type: 'walk',
        duration: directWalkTimeMin,
        distance: Math.round(directWalkDistanceKm * 1000)
      }]
    }

    if (directWalkTimeMin <= fastestBusTime) {
      alternatives.unshift(walkOption)
    } else {
      alternatives.push(walkOption)
    }
    // Re-rank
    alternatives.forEach((alt: any, idx: number) => { alt.routeRank = idx + 1 })
  }

  if (alternatives.length > 0) {
    alternativeRoutes.value = alternatives
    showAlternatives.value = true
    return
  }
  
  // 3. Găsește traseul de autobuz care conectează cele două stații
  const busRoute = await findConnectingRoute(startStation, endStation)
  
  if (busRoute) {
    
    if (busRoute.type === 'direct') {
      // DIRECT ROUTE
      const route = busRoute.route1
      const routeStations = busRoute.stations1
      
      
      const startIndex = routeStations.findIndex(s => s.id === startStation.id)
      const endIndex = routeStations.findIndex(s => s.id === endStation.id)
      
      emit('routeSelected', route.id, routeStations)
      
      const routingData = await calculateBothWalkingRoutes(userLoc, startStation, endStation, destination)
      
      if (routingData) {
        const stationsBetween = Math.abs(endIndex - startIndex)
        const relevantStations = startIndex < endIndex 
          ? routeStations.slice(startIndex, endIndex + 1)
          : routeStations.slice(endIndex, startIndex + 1).reverse()
        
        try {
          const shapeData = await apiService.getRouteSegment(route.id, startStation.id, endStation.id)
          if (shapeData && shapeData.points && shapeData.points.length > 0) {
            multimodalBusPath.value = trimShapeToStations(shapeData.points, startStation, endStation)
          } else {
            multimodalBusPath.value = await loadRoutePath(null, relevantStations)
          }
        } catch {
          multimodalBusPath.value = await loadRoutePath(null, relevantStations)
        }
        
        multimodalData.value = {
          startLocation: t('yourLocation'),
          endLocation: destination.name,
          boardingStation: startStation.name,
          alightingStation: endStation.name,
          busLine: route.routeNumber,
          busColor: routeColors.value[route.id] || '#3b82f6',
          busStationsList: relevantStations.map(s => s.name),
          firstWalkDistance: routingData.firstDistance,
          firstWalkTime: routingData.firstTime,
          secondWalkDistance: routingData.secondDistance,
          secondWalkTime: routingData.secondTime,
          busTime: Math.max(stationsBetween * 2, 2),
          busStationsCount: stationsBetween,
          busStartTime: '',
          busEndTime: '',
          departureTime: '',
          arrivalTime: ''
        }
        
        showMultimodal.value = true
        showDirections.value = false
      }
    } else if (busRoute.type === 'transfer') {
      // TRANSFER ROUTE
      const route1 = busRoute.route1
      const route2 = busRoute.route2
      const transferStation = busRoute.transferStation
      const stations1 = busRoute.stations1
      const stations2 = busRoute.stations2
      
      if (!route2 || !transferStation || !stations2) {
        return
      }
      
      
      // Calculăm rutele de mers pe jos (start → prima stație, ultima stație → destinație)
      const routingData = await calculateBothWalkingRoutes(userLoc, startStation, endStation, destination)
      
      if (routingData) {
        // Calculăm numărul de stații pentru fiecare segment
        const startIndex1 = stations1.findIndex(s => s.id === startStation.id)
        const transferIndex1 = stations1.findIndex(s => s.id === transferStation.id)
        const route1StationsCount = Math.abs(transferIndex1 - startIndex1)
        
        const transferIndex2 = stations2.findIndex(s => s.id === transferStation.id)
        const endIndex2 = stations2.findIndex(s => s.id === endStation.id)
        const route2StationsCount = Math.abs(endIndex2 - transferIndex2)
        
        
        // Calculăm și afișăm traseele de autobuz pe hartă
        try {
          // Primul segment de autobuz (start → transfer)
          const segment1 = await apiService.getRouteSegment(route1.id, startStation.id, transferStation.id)
          if (segment1 && segment1.points && segment1.points.length > 0) {
            walkingPath.value = trimShapeToStations(segment1.points, startStation, transferStation)
          }

          // Al doilea segment de autobuz (transfer → end)
          const segment2 = await apiService.getRouteSegment(route2.id, transferStation.id, endStation.id)
          if (segment2 && segment2.points && segment2.points.length > 0) {
            secondWalkingPath.value = trimShapeToStations(segment2.points, transferStation, endStation)
          }
        } catch {
        }
        
        // Populăm datele pentru panoul de transfer
        transferData.value = {
          startName: userLoc.name || t('yourLocation'),
          endName: destination.name || t('theDestination'),
          boardingStation: startStation,
          transferStation: transferStation,
          transferStation2: null,
          alightingStation: endStation,
          route1Number: route1.routeNumber,
          route1Color: routeColors.value[route1.id] || '#3b82f6',
          route1StationsCount: route1StationsCount,
          route2Number: route2.routeNumber,
          route2Color: routeColors.value[route2.id] || '#10b981',
          route2StationsCount: route2StationsCount,
          route3Number: '',
          route3Color: '#dc2626',
          route3StationsCount: 0,
          firstWalkDistance: routingData.firstDistance,
          firstWalkTime: routingData.firstTime,
          busTime1: calculateBusTime(route1StationsCount),
          busTime2: calculateBusTime(route2StationsCount),
          busTime3: 0,
          secondWalkDistance: routingData.secondDistance,
          secondWalkTime: routingData.secondTime,
          bus1StartTime: '',
          bus1EndTime: '',
          bus2StartTime: '',
          bus2EndTime: '',
          bus3StartTime: '',
          bus3EndTime: '',
          departureTime: '',
          arrivalTime: ''
        }
        
        
        // Afișăm panoul
        showTransfer.value = true
        showMultimodal.value = false
        showDirections.value = false
      }
    }
    
    // Centrează harta
    const bounds = L.latLngBounds(
      [userLoc.lat, userLoc.lon],
      [startStation.latitude, startStation.longitude]
    )
    bounds.extend([endStation.latitude, endStation.longitude])
    bounds.extend([destination.lat, destination.lon])
    
    if (map.value?.leafletObject) {
      fitTrip(bounds)
    }
  } else {
    showToast(t('noRouteToDestination'), 'error')
  }
}

// Închide panoul de direcții
const closeDirections = () => {
  showDirections.value = false
  walkingPath.value = []
  snappedStart.value = null
  snappedEnd.value = null
  walkingStart.value = null
  walkingEnd.value = null
  selectedAddress.value = null
}

// Închide panoul multimodal
const closeMultimodal = () => {
  showMultimodal.value = false
  walkingPath.value = []
  secondWalkingPath.value = []
  thirdBusPath.value = []
  multimodalBusPath.value = []
  routePath.value = []
  actualWalkingPath.value = []
  actualSecondWalkingPath.value = []
  completeRoutePath.value = []
  completeBusRoute1.value = []
  completeBusRoute2.value = []
  walkingStart.value = null
  walkingEnd.value = null
  secondWalkingStart.value = null
  secondWalkingEnd.value = null
  snappedStart.value = null
  snappedEnd.value = null
  selectedAddress.value = null
  emit('routeSelected', 0, [])
  multimodalData.value = {
    startLocation: '',
    endLocation: '',
    boardingStation: '',
    alightingStation: '',
    busLine: '',
    busColor: '#3b82f6',
    busStationsList: [],
    firstWalkDistance: 0,
    firstWalkTime: 0,
    secondWalkDistance: 0,
    secondWalkTime: 0,
    busTime: 0,
    busStationsCount: 0,
    busStartTime: '',
    busEndTime: '',
    departureTime: '',
    arrivalTime: ''
  }
}

// Handler pentru selectarea unei călătorii din istoric
const handleTripSelected = async (trip: TripHistoryItem) => {
  
  // Setăm locațiile
  savedUserLocation.value = trip.startCoords
  savedDestination.value = {
    lat: trip.endCoords.lat,
    lon: trip.endCoords.lon,
    name: trip.endLocation
  }
  
  // Găsim stațiile apropiate
  const startStation = findNearestStation(trip.startCoords.lat, trip.startCoords.lon, props.allStations)
  const endStation = findNearestStation(trip.endCoords.lat, trip.endCoords.lon, props.allStations)
  
  if (!startStation || !endStation) {
    return
  }
  
  // Fetch alternative routes
  const alternatives = await fetchAlternativeRoutes(startStation.id, endStation.id)

  // Add walking option for trip history too
  const dest = savedDestination.value!
  const walkDist = haversineKm(trip.startCoords.lat, trip.startCoords.lon, dest.lat, dest.lon)
  const walkTime = Math.round((walkDist / 5) * 60)
  const bestBus = alternatives.length > 0 ? alternatives[0].totalDuration : Infinity
  if (walkDist < 3 || walkTime <= bestBus) {
    const walkOpt = {
      routeId: 'walk-only',
      routeNumber: '',
      routeType: 'walk-only',
      totalDuration: walkTime,
      routeRank: 0,
      routeCategory: walkTime <= bestBus ? t('walkDirectly') : '',
      segments: [{ type: 'walk', duration: walkTime, distance: Math.round(walkDist * 1000) }]
    }
    if (walkTime <= bestBus) {
      alternatives.unshift(walkOpt)
    } else {
      alternatives.push(walkOpt)
    }
    alternatives.forEach((alt: any, idx: number) => { alt.routeRank = idx + 1 })
  }

  if (alternatives.length > 0) {
    alternativeRoutes.value = alternatives
    showAlternatives.value = true
    showTripHistory.value = false
  }
}

// Salvează călătoria în istoric când se selectează o rută
const saveTripToHistory = (route: any) => {
  if (!savedUserLocation.value || !savedDestination.value) {
    return
  }
  
  const busSegments = route.segments?.filter((s: any) => s.type === 'bus') || []
  const busLines = busSegments.map((s: any) => s.routeNumber)
  
  tripHistoryService.saveTrip({
    startLocation: t('yourLocation'),
    endLocation: savedDestination.value.name,
    startCoords: savedUserLocation.value,
    endCoords: { lat: savedDestination.value.lat, lon: savedDestination.value.lon },
    routeType: busSegments.length === 1 ? 'direct' : 'transfer',
    routeDetails: {
      busLines,
      totalDuration: route.totalDuration || 0,
      totalStations: route.totalStations || 0,
      transferStation: busSegments.length > 1 ? busSegments[0].endStation?.name : undefined
    }
  })
}

// Închide panoul de transfer
const closeTransfer = () => {
  showTransfer.value = false
  walkingPath.value = []
  secondWalkingPath.value = []
  thirdBusPath.value = []
  multimodalBusPath.value = []
  routePath.value = []
  actualWalkingPath.value = []
  actualSecondWalkingPath.value = []
  completeRoutePath.value = []
  completeBusRoute1.value = []
  completeBusRoute2.value = []
  walkingStart.value = null
  walkingEnd.value = null
  secondWalkingStart.value = null
  secondWalkingEnd.value = null
  snappedStart.value = null
  snappedEnd.value = null
  selectedAddress.value = null
  emit('routeSelected', 0, [])
  transferData.value = {
    startName: '',
    endName: '',
    boardingStation: null,
    transferStation: null,
    transferStation2: null,
    alightingStation: null,
    route1Number: '',
    route1Color: '#3b82f6',
    route1StationsCount: 0,
    route2Number: '',
    route2Color: '#3b82f6',
    route2StationsCount: 0,
    route3Number: '',
    route3Color: '#dc2626',
    route3StationsCount: 0,
    firstWalkDistance: 0,
    firstWalkTime: 0,
    busTime1: 0,
    busTime2: 0,
    busTime3: 0,
    secondWalkDistance: 0,
    secondWalkTime: 0,
    bus1StartTime: '',
    bus1EndTime: '',
    bus2StartTime: '',
    bus2EndTime: '',
    bus3StartTime: '',
    bus3EndTime: '',
    departureTime: '',
    arrivalTime: ''
  }
}

// Helper pentru a calcula timpul estimat de autobuz (2 minute per stație)
const calculateBusTime = (stationsCount: number): number => {
  return stationsCount * 2 // 2 minute per stație
}

// Watch pentru planul de călătorie selectat din Sidebar (Planificare tab)
watch(() => props.tripPlan, async (plan) => {
  if (!plan) return

  // Resetăm starea anterioară
  walkingPath.value = []
  secondWalkingPath.value = []
  thirdBusPath.value = []
  multimodalBusPath.value = []
  actualWalkingPath.value = []
  actualSecondWalkingPath.value = []
  completeRoutePath.value = []
  completeBusRoute1.value = []
  completeBusRoute2.value = []
  showMultimodal.value = false
  showTransfer.value = false
  showDirections.value = false

  const boarding = plan.boardingStation
  const alighting = plan.alightingStation
  const transfer = plan.transferStation ?? null
  const planBusSegments = (plan.busSegments ?? []).filter(segment => segment.routeId > 0)

  const resolveStationByName = (name?: string): Station | null => {
    if (!name) return null
    return props.allStations.find(station => station.name === name) ?? null
  }

  const firstBusSegment = planBusSegments[0] ?? null
  const secondBusSegment = planBusSegments[1] ?? null
  const thirdBusSegment = planBusSegments[2] ?? null

  const firstTransferStation = transfer
    ?? resolveStationByName(firstBusSegment?.endStationName)
  const secondTransferStation = thirdBusSegment
    ? resolveStationByName(secondBusSegment?.endStationName)
    : null

  // Colectăm toate căile pentru a calcula bounds
  const allPoints: [number, number][] = []

  // 1. Mers pe jos: origin → stație urcare (dacă originea e adresă, nu stație)
  if (plan.walkToStartMinutes && plan.walkToStartMinutes > 0) {
    actualWalkingPath.value = await buildWalkingPath({ lat: plan.originLat, lon: plan.originLon }, { lat: boarding.latitude, lon: boarding.longitude })
    allPoints.push(...actualWalkingPath.value)
  } else {
    allPoints.push([plan.originLat, plan.originLon])
  }

  // 2. Segmentele de autobuz (1, 2 și 3 dacă există)
  const firstBusRouteId = firstBusSegment?.routeId ?? plan.route1Id
  const firstBusEndStation = firstTransferStation ?? alighting

  if (firstBusRouteId > 0 && firstBusEndStation) {
    const busSegment1Path = await buildBusSegmentPath(firstBusRouteId, boarding, firstBusEndStation)
    if (busSegment1Path.length > 0) {
      walkingPath.value = busSegment1Path
      allPoints.push(...busSegment1Path)
    }
  }

  const secondBusRouteId = secondBusSegment?.routeId ?? plan.route2Id ?? 0
  const secondBusStartStation = firstTransferStation
  const secondBusEndStation = secondTransferStation ?? alighting

  if (plan.type === 'transfer' && secondBusRouteId > 0 && secondBusStartStation) {
    const busSegment2Path = await buildBusSegmentPath(secondBusRouteId, secondBusStartStation, secondBusEndStation)
    if (busSegment2Path.length > 0) {
      secondWalkingPath.value = busSegment2Path
      allPoints.push(...busSegment2Path)
    }
  }

  const thirdBusRouteId = thirdBusSegment?.routeId ?? 0
  if (plan.type === 'transfer' && thirdBusRouteId > 0 && secondTransferStation) {
    const busSegment3Path = await buildBusSegmentPath(thirdBusRouteId, secondTransferStation, alighting)
    if (busSegment3Path.length > 0) {
      thirdBusPath.value = busSegment3Path
      allPoints.push(...busSegment3Path)
    }
  }

  // 4. Mers pe jos: stație coborâre → destinație
  if (plan.walkToEndMinutes && plan.walkToEndMinutes > 0) {
    actualSecondWalkingPath.value = await buildWalkingPath({ lat: alighting.latitude, lon: alighting.longitude }, { lat: plan.destLat, lon: plan.destLon })
    allPoints.push(...actualSecondWalkingPath.value)
  } else {
    allPoints.push([plan.destLat, plan.destLon])
  }

  // Salvăm pentru panoul de detalii
  savedUserLocation.value = { lat: plan.originLat, lon: plan.originLon }
  savedDestination.value = { lat: plan.destLat, lon: plan.destLon, name: plan.destName }

  if (plan.type === 'direct') {
    // Stil identic cu varianta de rută alternativă directă: segmentul autobuzului
    // este păstrat în walkingPath (linie albastră groasă), cu panel multimodal.
    multimodalBusPath.value = []

    multimodalData.value = {
      startLocation: plan.originName,
      endLocation: plan.destName,
      boardingStation: boarding.name,
      alightingStation: alighting.name,
      busLine: plan.route1Number,
      busColor: plan.route1Color || '#3b82f6',
      busStationsList: [boarding.name, alighting.name],
      firstWalkDistance: 0,
      firstWalkTime: plan.walkToStartMinutes ?? 0,
      secondWalkDistance: 0,
      secondWalkTime: plan.walkToEndMinutes ?? 0,
      busTime: plan.stationsBetween * 2,
      busStationsCount: plan.stationsBetween ?? 0,
      busStartTime: '',
      busEndTime: '',
      departureTime: '',
      arrivalTime: ''
    }
    showMultimodal.value = true
  } else if (plan.type === 'transfer' && transfer) {
    const route2Color = secondBusSegment?.color || plan.route2Color || '#10b981'
    const route3Color = thirdBusSegment?.color || '#dc2626'
    const route2Stations = secondBusSegment?.stationCount ?? plan.route2StationsCount ?? 0
    const route3Stations = thirdBusSegment?.stationCount ?? 0

    transferData.value = {
      startName: plan.originName,
      endName: plan.destName,
      boardingStation: boarding,
      transferStation: firstTransferStation,
      transferStation2: secondTransferStation,
      alightingStation: alighting,
      route1Number: plan.route1Number,
      route1Color: plan.route1Color || '#3b82f6',
      route1StationsCount: plan.route1StationsCount ?? 0,
      route2Number: secondBusSegment?.routeNumber || plan.route2Number || '',
      route2Color,
      route2StationsCount: route2Stations,
      route3Number: thirdBusSegment?.routeNumber || '',
      route3Color,
      route3StationsCount: route3Stations,
      firstWalkDistance: 0,
      firstWalkTime: plan.walkToStartMinutes ?? 0,
      busTime1: (plan.route1StationsCount ?? 0) * 2,
      busTime2: route2Stations * 2,
      busTime3: route3Stations * 2,
      secondWalkDistance: 0,
      secondWalkTime: plan.walkToEndMinutes ?? 0,
      bus1StartTime: '',
      bus1EndTime: '',
      bus2StartTime: '',
      bus2EndTime: '',
      bus3StartTime: '',
      bus3EndTime: '',
      departureTime: '',
      arrivalTime: ''
    }
    showTransfer.value = true
  }

  // Fit bounds
  if (allPoints.length > 0 && map.value?.leafletObject) {
    const bounds = L.latLngBounds(allPoints)
    fitTrip(bounds)
  }
}, { deep: true })

// Set trip mode
const setTripMode = (enabled: boolean) => {
  tripMode.value = enabled
}

const showNotificationFeedback = (
  message: string,
  type: 'success' | 'error' | 'info' = 'info'
) => {
  notificationFeedback.value = { message, type }

  if (notificationFeedbackTimeout) {
    clearTimeout(notificationFeedbackTimeout)
  }

  notificationFeedbackTimeout = window.setTimeout(() => {
    notificationFeedback.value = null
    notificationFeedbackTimeout = null
  }, 4200)
}

// Handle route search request from EnhancedSearch
const handleRouteSearchRequested = async (
  origin: { lat: number; lon: number; name: string },
  destination: { lat: number; lon: number; name: string }
) => {
  
  // Use multimodal route handler
  await handleMultimodalRouteRequested(
    { lat: origin.lat, lon: origin.lon },
    destination
  )
}

// Expunem metoda pentru a putea fi apelată din componenta părinte
defineExpose({
  centerMap,
  showAddressLocation,
  setTripMode,
  setSidebarOpen: (open: boolean) => { showSidebar.value = open },
  invalidateSize: () => {
    // Forțează recalcularea dimensiunii hărții
    // map.value este componenta <l-map>, leafletObject este instanța Leaflet reală
    if (map.value && map.value.leafletObject) {
      map.value.leafletObject.invalidateSize()
    }
  }
})

// Handler pentru notificări
const handleNotificationToggle = async (payload: { stationId: number; routeId?: number }) => {
  const { stationId, routeId } = payload

  try {
    const notificationSettings = getNotificationSettings()
    const routeMatches = (routeId ?? null) === (notificationSettings.routeId ?? null)
    
    if (notificationSettings.enabled && notificationSettings.stationId === stationId && routeMatches) {
      // Dezactivează notificările
      disableNotifications()
      showNotificationFeedback(t('notifActiveAllLines'), 'info')
    } else {
      if (!('Notification' in window)) {
        showNotificationFeedback(t('notifPermissionError'), 'error')
        return
      }

      const success = await enableNotifications(stationId, routeId)

      if (success) {
        showNotificationFeedback(
          routeId
            ? t('notifActiveForStation', '', { routeId: String(routeId) })
            : t('notifActiveAllLines'),
          'success'
        )
      } else {
        showNotificationFeedback(t('notifPermissionError'), 'error')
      }
    }
  } catch {
    showNotificationFeedback(t('notifGenericError'), 'error')
  }
}

// ETA pentru autobuzele care vin spre o stație (logica pură e în utils/liveBuses).
// Folosește toate autobuzele live, nu doar cele desenate pe hartă.
const getStationETAs = (stationId: number): StationEta[] => {
  const buses = liveBusesStore.buses
  const station = props.allStations?.find(s => s.id === stationId)
    ?? props.stations?.find(s => s.id === stationId)
  if (!station) return []

  const busLines = new Map(buses.map(b => [b.routeId, b.routeNumber]))
  return computeStationEtas(station, buses, {
    routeColors: routeColors.value,
    routeLabel: routeId => busLines.get(routeId) || String(routeId)
  })
}

// Sosirile se calculează doar pentru stația al cărei popup e deschis
const openStopId = ref<number | null>(null)
const openStopArrivals = computed(() => openStopId.value === null ? [] : getStationETAs(openStopId.value))
</script>

<style scoped>
.map-container {
  height: 100dvh;
  width: 100%;
  position: relative;
  overflow: hidden;
  background: var(--map-ground);
}

/* Asigură-te că Leaflet își încarcă corect iconițele */
:deep(.leaflet-container) {
  font-family: var(--font-sans);
  height: 100% !important;
  width: 100% !important;
  background: var(--map-ground);
}

:deep(.leaflet-control-attribution) {
  background: color-mix(in srgb, var(--bg-primary) 82%, transparent);
  color: var(--text-secondary);
}

:deep(.leaflet-control-attribution a) {
  color: var(--accent-primary);
}

/* Pe telefon atribuirea stă deasupra barei de navigare și a panoului de jos */
.map-container--sheet-collapsed { --sheet-cover: 96px; }
.map-container--sheet-half { --sheet-cover: min(340px, calc(100dvh - 160px)); }

@media (max-width: 767px) {
  :deep(.leaflet-bottom) {
    bottom: calc(max(var(--nav-height), calc(59px + var(--safe-bottom))) + var(--sheet-cover, 0px));
  }
}

.sidebar-toggle-btn {
  position: fixed;
  top: 16px;
  left: 16px;
  z-index: 1100;
  background: var(--bg-primary);
  color: var(--text-primary);
  border: 1px solid var(--border-subtle);
  border-radius: var(--radius-md);
  width: 44px;
  height: 44px;
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
  box-shadow: var(--shadow-md);
  transition: var(--transition-colors);
}

.sidebar-toggle-btn:hover {
  background: var(--bg-tertiary);
}

.sidebar-toggle-btn:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus), var(--shadow-md);
}

/* Toast Notifications */
.toast-notification {
  position: fixed;
  top: 80px;
  left: 50%;
  transform: translateX(-50%);
  width: max-content;
  max-width: calc(100vw - 32px);
  padding: 12px 20px;
  border-radius: var(--radius-md);
  font-size: 15px;
  font-weight: var(--fw-semibold);
  z-index: 9999;
  box-shadow: var(--shadow-lg);
  pointer-events: none;
  background: var(--bg-inverse);
  color: var(--text-inverse);
}

.toast--success { background: var(--color-success); color: #fff; }
.toast--error { background: var(--color-danger); color: #fff; }
.toast--info { background: var(--bg-inverse); color: var(--text-inverse); }

.toast-enter-active, .toast-leave-active {
  transition: opacity 0.3s, transform 0.3s;
}
.toast-enter-from, .toast-leave-to {
  opacity: 0;
  transform: translate(-50%, -20px);
}

/* Pinii unei călătorii: origine (cerc), urcare/coborâre (stație), transfer, destinație (pătrat) */
.trip-pin {
  display: flex;
  flex-direction: column;
  align-items: center;
  filter: drop-shadow(0 2px 4px rgba(22, 24, 29, 0.25));
}

.pin-bubble {
  display: flex;
  align-items: center;
  justify-content: center;
  border-radius: 50%;
  border: 3px solid #fff;
}

.pin-tail {
  width: 0;
  height: 0;
  border-left: 5px solid transparent;
  border-right: 5px solid transparent;
  margin-top: -1px;
}

.origin-pin .pin-bubble {
  width: 26px;
  height: 26px;
  background: var(--accent-primary);
}

.boarding-pin .pin-bubble,
.alighting-pin .pin-bubble {
  width: 24px;
  height: 24px;
  background: #16181d;
}
.boarding-tail,
.alighting-tail {
  border-top: 9px solid #16181d;
}

.transfer-pin .pin-bubble {
  width: 30px;
  height: 30px;
  background: #e8a100;
}
.transfer-pin .pin-bubble svg {
  stroke: #16181d;
}

.dest-pin .pin-bubble {
  width: 28px;
  height: 28px;
  border-radius: 6px;
  background: #16181d;
}
.dest-tail {
  border-top: 11px solid #16181d;
}

/* Confirmarea alertelor de sosire */
.notification-feedback {
  position: fixed;
  top: 80px;
  left: 50%;
  transform: translateX(-50%);
  z-index: 1400;
  width: max-content;
  max-width: calc(100vw - 32px);
  padding: 10px 16px;
  border-radius: var(--radius-md);
  font-size: 13px;
  font-weight: var(--fw-semibold);
  box-shadow: var(--shadow-lg);
  border: 1px solid currentColor;
}

.notification-feedback.success {
  background: var(--color-success-soft);
  color: var(--color-success);
}

.notification-feedback.error {
  background: var(--color-danger-soft);
  color: var(--color-danger);
}

.notification-feedback.info {
  background: var(--color-info-soft);
  color: var(--color-info);
}
</style>
