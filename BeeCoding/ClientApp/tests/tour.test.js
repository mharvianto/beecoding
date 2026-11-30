import { beforeEach, expect, test } from 'vitest';
import { TOUR_KEY, tourFor, tourState, markTourSeen, declineTours, visibleTarget } from '../src/lib/tour';

beforeEach(() => localStorage.clear());

test('only the student pages have a tour', () => {
  expect(tourFor('/boards')).toBe('boards');
  expect(tourFor('/boards/demo')).toBe('board');
  expect(tourFor('/boards/demo/problems/sum')).toBe('solve');
  expect(tourFor('/practice/sum')).toBe('solve');
  for (const p of ['/practice', '/boards/demo/problems', '/boards/demo/problems/new', '/boards/demo/problems/sum/edit', '/account'])
    expect(tourFor(p)).toBeNull();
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
