import assert from 'node:assert/strict'
import test from 'node:test'
import { checkClip, formatTime, parseTime } from './clips.js'

test('reads the same times as the API', () => {
  const times = { 90: 90, '1:30': 90, '0:01:30.5': 90.5, '75:00': 4500, '1:60': null, '1:75:00': null, '-5': null, abc: null, '': null }
  for (const [text, seconds] of Object.entries(times)) assert.equal(parseTime(text), seconds, text)
})

test('writes times that can be read again', () => {
  for (const [seconds, text] of [[0, '0:00'], [90.57, '1:30.5'], [59.99, '0:59.9'], [3661, '1:01:01'], [1.1, '0:01.1']]) {
    assert.equal(formatTime(seconds), text)
    assert.ok(parseTime(text) <= seconds)
  }
})

test('explains what is wrong with a clip', () => {
  assert.equal(checkClip({ start: '0', end: '3:00' }, 200, true), null)
  assert.match(checkClip({ start: '0', end: '3:01' }, 200, true), /Short can be up to 3/)
  assert.match(checkClip({ start: '5', end: '5' }, 200, false), /after the start/)
  assert.match(checkClip({ start: '0', end: '3:30' }, 200, false), /ends at 3:20/)
  assert.equal(checkClip({ start: '0', end: '3:30' }, null, false), null)
})
