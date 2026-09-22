// 18 属性的官方配色（微调为在浅底上更耐看）
export const TYPE_COLORS = {
  '一般': '#8f9388',
  '火':   '#e2552b',
  '水':   '#2f7fe0',
  '电':   '#d9a400',
  '草':   '#3f9e4d',
  '冰':   '#2fb3c9',
  '格斗': '#bb4a37',
  '毒':   '#8e44b8',
  '地面': '#c4762f',
  '飞行': '#7d94d8',
  '超能力': '#e0417a',
  '虫':   '#7fa320',
  '岩石': '#a8922f',
  '幽灵': '#665a99',
  '龙':   '#4a5fd6',
  '恶':   '#57515f',
  '钢':   '#5f93a4',
  '妖精': '#e07ba3',
}

export const TYPE_ORDER = ['一般','火','水','电','草','冰','格斗','毒','地面','飞行','超能力','虫','岩石','幽灵','龙','恶','钢','妖精']

export function typeColor(t) { return TYPE_COLORS[t] || '#8f9388' }

export function hexToRgb(hex) {
  const h = (hex || '#888888').replace('#', '')
  const n = parseInt(h.length === 3 ? h.split('').map(c => c + c).join('') : h, 16)
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255]
}

export function rgba(hex, a) {
  const c = hexToRgb(hex)
  return 'rgba(' + c[0] + ', ' + c[1] + ', ' + c[2] + ', ' + a + ')'
}

/** 朝白色混合，t=0 原色，t=1 纯白 */
export function lighten(hex, t) {
  const c = hexToRgb(hex)
  const m = (v) => Math.round(v + (255 - v) * t)
  return '#' + [m(c[0]), m(c[1]), m(c[2])].map(v => v.toString(16).padStart(2, '0')).join('')
}

/** 朝黑色混合 */
export function darken(hex, t) {
  const c = hexToRgb(hex)
  const m = (v) => Math.round(v * (1 - t))
  return '#' + [m(c[0]), m(c[1]), m(c[2])].map(v => v.toString(16).padStart(2, '0')).join('')
}

/** 把颜色拉向一个目标色 */
export function mix(hex, target, t) {
  const a = hexToRgb(hex), b = hexToRgb(target)
  return '#' + a.map((v, i) => Math.round(v + (b[i] - v) * t).toString(16).padStart(2, '0')).join('')
}

/** 该颜色上的可读文字色（深 / 浅） */
export function readableOn(hex) {
  const c = hexToRgb(hex)
  const lum = (0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]) / 255
  return lum > 0.62 ? '#241d15' : '#ffffff'
}

/** 属性渐变：单属性用同色系，双属性两色过渡 */
export function typeGradient(types) {
  const list = (types || []).filter(Boolean)
  if (list.length === 0) return 'linear-gradient(120deg, #b9b1a4, #8d8377)'
  if (list.length === 1) return 'linear-gradient(120deg, ' + typeColor(list[0]) + ', ' + darken(typeColor(list[0]), .18) + ')'
  return 'linear-gradient(120deg, ' + typeColor(list[0]) + ', ' + typeColor(list[1]) + ')'
}
