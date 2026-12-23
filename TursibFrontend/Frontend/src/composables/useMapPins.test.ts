import { describe, expect, it, vi } from 'vitest'
import { ref } from 'vue'
import { useMapPins } from './useMapPins'

const addFavorite = vi.hoisted(() => vi.fn(async () => ({ id: '1' })))
vi.mock('@/composables/useFavorites', () => ({ useFavorites: () => ({ addFavorite }) }))
vi.mock('@/services/geocodingService', () => ({ reverseGeocode: vi.fn(async () => 'Piața Mică 2') }))

const setup = (signedIn: boolean) => {
  const notify = vi.fn()
  const onDestination = vi.fn()
  const pins = useMapPins({ isAuthenticated: ref(signedIn), notify, onDestination, onOrigin: vi.fn(), t: key => key })
  return { pins, notify, onDestination }
}

describe('useMapPins', () => {
  it('names a dropped pin with its address and hands it on once', async () => {
    const { pins, onDestination } = setup(false)
    const dropping = pins.dropPin(45.8, 24.1)
    expect(pins.pinnedLocation.value?.name).toBe('loadingAddress')
    await dropping

    pins.navigateToPin()
    pins.navigateToPin()
    expect(onDestination).toHaveBeenCalledExactlyOnceWith({ lat: 45.8, lon: 24.1, name: 'Piața Mică 2' })
    expect(pins.pinnedLocation.value).toBeNull()
  })

  it('saves a favourite only for a signed-in user', async () => {
    const guest = setup(false)
    await guest.pins.dropPin(45.8, 24.1)
    await guest.pins.addPinToFavorites()
    expect(addFavorite).not.toHaveBeenCalled()
    expect(guest.notify).toHaveBeenCalledWith('loginRequired', 'error')

    const user = setup(true)
    await user.pins.dropPin(45.8, 24.1)
    await user.pins.addPinToFavorites()
    expect(addFavorite).toHaveBeenCalledWith(expect.objectContaining({ name: 'Piața Mică 2', type: 'custom', icon: 'pin' }))
    expect(user.notify).toHaveBeenCalledWith('addedToFavorites', 'success')
    expect(user.pins.pinnedLocation.value).toBeNull()
  })
})
