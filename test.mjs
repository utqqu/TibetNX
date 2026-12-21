import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {runInNewContext} from 'node:vm'
import test from 'node:test'

const journal = readFileSync(new URL('./TibetNX_2512_v022_ManufacturingStudio.cs', import.meta.url), 'utf8')
const calc = {}
for (const name of ['finite', 'previewValue', 'nominal', 'rotary']) {
  const line = journal.split(/\r?\n/).find(s => s.startsWith('function ' + name + '('))
  assert.ok(line, 'Missing report function ' + name)
  runInNewContext(line.replaceAll('""', '"'), calc, {timeout: 1000})
}
test('Nominal milling data in metric units', () => {
  const data = calc.nominal(10, 3000, 1200, 4)
  assert.ok(Math.abs(data.vc - 30 * Math.PI) < 1e-10)
  assert.equal(data.fn, 0.4)
  assert.equal(data.fz, 0.1)
  assert.equal(calc.nominal(10, 3000, 1200, 0).fz, null)
  assert.equal(calc.nominal(10, 0, 1200, 4), null)
})
test('Pure rotation at fixed diameter', () => {
  assert.ok(Math.abs(calc.rotary(2000, 500) - 28.6478897565) < 1e-9)
  assert.equal(calc.rotary(0, 500), null)
  assert.equal(calc.rotary(100, Infinity), null)
})
test('Preview excludes unsupported values', () => {
  const preview = (unit, inherited, expression, pct) =>
    calc.previewValue('800', unit, inherited, expression, pct)[0]
  assert.equal(preview('PerMinute','false','',25), 1000)
  assert.equal(preview('PerRevolution','false','',25), null)
  assert.equal(preview('PerMinute','true','',25), null)
  assert.equal(preview('PerMinute','false','feed_var',25), null)
  assert.equal(preview('PerMinute','false','',101), null)
})
