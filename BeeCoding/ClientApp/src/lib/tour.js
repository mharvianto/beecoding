// The page tours for students: a few highlighted steps on Boards, a board, and the two solve pages (driver.js, loaded on use).
// The state is one synced preference: absent = not asked yet, 'off' = said no, otherwise the tours already shown ("boards,solve").
// A step names an element by its data-tour attribute and is left out when that element is not on the screen (phone menu, folded pane).
import { ref } from 'vue';
import { tr } from './i18n';

export const TOUR_KEY = 'beecoding.tour';
export const tourReplay = ref(0);   // bumped by the user menu: show this page's tour again

export const TOURS = {
  boards: [
    ['join', 'Join your class', 'Type the join code your teacher gave you, then press Join. The board then appears below.'],
    ['nav-practice', 'Practice on your own', 'Problems you can solve any time for XP, with no class needed.'],
    ['user-menu', 'Your account', 'Settings are here. You can also show a page tour again from this menu.'],
  ],
  board: [
    ['board-problems', 'Open a problem', 'All problems of this board are listed here. Pick one to solve it.'],
    ['board-view', 'Class progress', 'See how the board is going, as a wall of cards or as a grid.'],
  ],
  solve: [
    ['statement', 'Read the problem', 'The statement and the sample inputs are here.'],
    ['editor', 'Write your code', 'Your code is saved on this device while you type.'],
    ['io', 'Try it first', 'Put an input in the stdin box, press Run, and read the output beside it. Run is not graded.'],
    ['submit', 'Submit', 'Submit sends your code to be graded against all test cases.'],
    ['history', 'Your results', 'Each submission and its verdict appears here.'],
  ],
};

export function tourFor(path) {
  if (path === '/boards') return 'boards';
  if (/^\/boards\/[^/]+$/.test(path)) return 'board';
  if (/^\/boards\/[^/]+\/problems\/(?!new$)[^/]+$/.test(path) || /^\/practice\/[^/]+$/.test(path)) return 'solve';
  return null;
}

/** 'ask' (never answered), 'show' (said yes, this one not seen yet) or 'no'. */
export function tourState(id) {
  try {
    const v = localStorage.getItem(TOUR_KEY);
    if (v === null) return 'ask';
    return v === 'off' || v.split(',').includes(id) ? 'no' : 'show';
  } catch { return 'no'; }   // storage blocked: never nag, the user menu still works
}

export function markTourSeen(id) {
  try {
    const v = localStorage.getItem(TOUR_KEY);
    const seen = v && v !== 'off' ? v.split(',') : [];
    if (v !== 'off' && !seen.includes(id)) localStorage.setItem(TOUR_KEY, [...seen, id].join(','));
  } catch { /* the choice just does not persist */ }
}

export function declineTours() {
  try { localStorage.setItem(TOUR_KEY, 'off'); } catch { /* the choice just does not persist */ }
}

export function visibleTarget(name) {
  const el = document.querySelector(`[data-tour="${name}"]`);
  return el && el.getClientRects().length ? el : null;
}

/** Starts the tour with the steps that are on the screen. Returns the driver (to destroy on leaving the page), or null. */
export async function startTour(id) {
  const [{ driver }] = await Promise.all([import('driver.js'), import('driver.js/dist/driver.css')]);
  const steps = TOURS[id].flatMap(([name, title, text]) => {
    const element = visibleTarget(name);
    return element ? [{ element, popover: { title: tr(title), description: tr(text) } }] : [];
  });
  if (!steps.length) return null;
  const d = driver({
    steps,
    popoverClass: 'bee-tour',
    animate: !window.matchMedia?.('(prefers-reduced-motion: reduce)').matches,
    disableActiveInteraction: true,   // a click on the highlighted Submit must not submit mid-tour
    showProgress: true,
    progressText: '{{current}} / {{total}}',
    nextBtnText: tr('Next'),
    prevBtnText: tr('Back'),
    doneBtnText: tr('Done'),
    closeBtnLabel: tr('Close'),
  });
  d.drive();
  return d;
}
