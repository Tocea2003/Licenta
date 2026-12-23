import { haversineKm, type GeoPoint } from '@/utils/geo'

/** Cele mai apropiate stații de utilizator, cu distanța în kilometri. */
export function nearestStations<T extends GeoPoint>(
  user: { lat: number; lon: number } | null,
  stations: readonly T[],
  limit = 10,
): (T & { distance: number })[] {
  if (!user?.lat || !user.lon) return []
  return stations
    .filter(station => typeof station?.latitude === 'number' && typeof station.longitude === 'number')
    .map(station => ({ ...station, distance: haversineKm(user.lat, user.lon, station.latitude, station.longitude) }))
    .sort((a, b) => a.distance - b.distance)
    .slice(0, limit)
}
