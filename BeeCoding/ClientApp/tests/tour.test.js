import { beforeEach, expect, test } from 'vitest';
import { TOUR_KEY, tourFor, tourState, markTourSeen, declineTours, visibleTarget } from '../src/lib/tour';

beforeEach(() => localStorage.clear());

test('each role has its own tours, only on its pages', () => {
  expect(tourFor('/boards')).toBe('boards');
  expect(tourFor('/boards/demo')).toBe('board');
  expect(tourFor('/boards/demo/problems/sum')).toBe('solve');
  expect(tourFor('/practice/sum')).toBe('solve');
  for (const p of ['/boards/demo/problems', '/bank', '/account'])
    expect(tourFor(p)).toBeNull();
  expect(tourFor('/boards', true)).toBe('t-boards');
  expect(tourFor('/boards/demo', true)).toBe('t-board');
  expect(tourFor('/boards/demo/problems', true)).toBe('t-problems');
  for (const p of ['/boards/demo/problems/sum', '/practice/sum', '/boards/demo/stats']) expect(tourFor(p, true)).toBeNull();
  for (const teacher of [false, true]) {
    expect(tourFor('/practice', teacher)).toBe('practice');
    for (const p of ['/bank/new', '/bank/sum/edit', '/boards/demo/problems/new', '/boards/demo/problems/sum/edit']) expect(tourFor(p, teacher)).toBe('author');
  }
});

test('asked once, then each page once; a no stays a no', () => {
  expect(tourState('boards')).toBe('ask');
  markTourSeen('boards');
  expect(tourState('boards')).toBe('no');
  expect(tourState('solve')).toBe('show');
  markTourSeen('solve'); markTourSeen('solve');
  expect(localStorage.getItem(TOUR_KEY)).toBe('boards,solve');
  declineTours();
  markTourSeen('board');   // replayed from the menu after saying no
  expect(localStorage.getItem(TOUR_KEY)).toBe('off');
  expect(tourState('board')).toBe('no');
});

test('a step whose element is missing or not rendered is left out', () => {
  document.body.innerHTML = '<div data-tour="join"></div>';
  expect(visibleTarget('join')).toBeNull();   // jsdom renders nothing, like a hidden element
  expect(visibleTarget('editor')).toBeNull();
});
