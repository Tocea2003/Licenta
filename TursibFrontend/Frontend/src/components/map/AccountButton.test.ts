import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import AccountButton from '@/components/map/AccountButton.vue'
import LineFilterChips from '@/components/map/LineFilterChips.vue'

const props = { username: 'ion.lupu@example.test', isAuthenticated: true, isAdmin: false, isDark: false }

describe('AccountButton', () => {
  it('keeps settings reachable from the avatar', async () => {
    const wrapper = mount(AccountButton, { props })
    const avatar = wrapper.find('.account__avatar')
    expect(avatar.text()).toBe('IL')

    await avatar.trigger('click')
    await wrapper.findAll('.account__item')[0]!.trigger('click')

    expect(wrapper.emitted('menu')).toEqual([['settings']])
    expect(wrapper.find('.account__menu').exists()).toBe(false)
    wrapper.unmount()
  })

  it('offers sign in to a visitor', async () => {
    const wrapper = mount(AccountButton, { props: { ...props, isAuthenticated: false } })
    await wrapper.find('.account__avatar').trigger('click')
    await wrapper.find('.account__item:last-child').trigger('click')
    expect(wrapper.emitted('menu')).toEqual([['login']])
    wrapper.unmount()
  })
})

describe('LineFilterChips', () => {
  it('marks the chosen filter and reports a new one', async () => {
    const wrapper = mount(LineFilterChips, { props: { modelValue: 'all' as const } })
    const chips = wrapper.findAll('button')
    expect(chips.map(chip => chip.attributes('aria-pressed'))).toEqual(['true', 'false', 'false'])

    await chips[2]!.trigger('click')
    expect(wrapper.emitted('update:modelValue')).toEqual([['nearby']])
    wrapper.unmount()
  })
})
