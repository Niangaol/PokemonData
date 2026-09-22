import COLORS from './pokemon-colors.json'
import { typeColor, hexToRgb, lighten, darken, mix, rgba } from './types'

const DEX = COLORS.dex || {}
const FORMS = COLORS.forms || {}

/**
 * 取某只宝可梦的专属配色：优先用精灵图采样主色，缺失时回落属性色。
 */
export function pokeTheme(no, formIdx = 0, types = []) {
  let pair = null
  if (formIdx > 0) pair = FORMS[no + '_' + formIdx] || null
  if (!pair) pair = DEX[String(no)] || null
  let a, b, duo
  if (pair) { a = pair[0]; b = pair[1]; duo = true }
  else if (types && types.length) {
    a = typeColor(types[0])
    b = types[1] ? typeColor(types[1]) : darken(a, .22)
    duo = types.length > 1
  } else { a = '#8d8377'; b = '#6b6259'; duo = false }

  const deep = mix(darken(a, .42), '#241d15', .35)
  const c = hexToRgb(a)
  const lum = (0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]) / 255

  const grad = duo
    ? 'linear-gradient(125deg, ' + a + ' 0%, ' + mix(a, b, .55) + ' 52%, ' + b + ' 100%)'
    : 'linear-gradient(125deg, ' + lighten(a, .12) + ' 0%, ' + a + ' 48%, ' + darken(a, .2) + ' 100%)'

  return {
    a, b, duo, deep,
    tint: lighten(a, .90),
    tint2: lighten(b, .90),
    glow: rgba(a, .30),
    onA: lum > 0.68 ? '#2a2115' : '#ffffff',
    gradient: grad,
  }
}

/** 列表卡片用的浅色渐变（适合长时间浏览） */
export function pokeTint(no, formIdx = 0, types = []) {
  const t = pokeTheme(no, formIdx, types)
  return Object.assign({}, t, {
    wash: 'radial-gradient(120% 88% at 12% 0%, ' + rgba(t.a, .30) + ' 0%, transparent 58%), '
      + 'linear-gradient(158deg, ' + lighten(t.a, .90) + ' 0%, ' + lighten(t.b, .93) + ' 52%, #ffffff 100%)',
    washHover: 'radial-gradient(120% 88% at 12% 0%, ' + rgba(t.a, .40) + ' 0%, transparent 60%), '
      + 'linear-gradient(158deg, ' + lighten(t.a, .84) + ' 0%, ' + lighten(t.b, .88) + ' 52%, ' + lighten(t.b, .97) + ' 100%)',
  })
}

export function hasSpriteColor(no, formIdx = 0) {
  return !!(formIdx > 0 ? FORMS[no + '_' + formIdx] : DEX[String(no)])
}
