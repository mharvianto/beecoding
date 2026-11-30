// The page tours: a few highlighted steps (driver.js, loaded on use). Students: Boards, a board, the two solve pages. Teachers
// ('t-' ids): Boards, a board, its problem list. Both: the Practice list and the problem editor.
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
    ['statement', 'Read the problem', 'Read the task here. If there are Sample buttons below it, one press puts that example into the input box.'],
    ['editor', 'Write your code', 'Your code is saved on this device while you type.'],
    ['io', 'Try it first', 'Type an input in the input box (labelled stdin), press Run, and read the output beside it. Run is not graded.'],
    ['submit', 'Submit', 'Submit sends your code to be graded against all test cases.'],
    ['history', 'Your results', 'Each submission and its result appears here. Accepted means every test passed; otherwise read the message and fix your code. Your output must match exactly: only spaces at the end of a line and empty lines at the end are ignored.'],
    ['ai-hint', 'Stuck? Ask for a hint', 'Open the AI tutor. It reads your code and error messages and gives hints, not the answer; asking again gives more detail. There is a daily limit, and your teacher can see on the board that you asked.'],
    ['ai-hint-practice', 'Stuck? Ask for a hint', 'Open the AI tutor. It reads your code and error messages and gives hints, not the answer; asking again gives more detail. There is a daily limit.'],
    ['peers', 'Classmates', 'Unless it is exam time or the teacher has hidden it, classmates can see your code and result on the board. This button hides yours: they then only see that you tried. Teachers always see it.'],
  ],
  practice: [
    ['pr-filters', 'Find a problem', 'Search by title or tag, or filter by level and status.'],
    ['pr-first', 'Start here', 'Never written a program? This opens a very small problem and guides you to your first Accepted.'],
    ['pr-pick', 'Recommended for you', 'Not sure what to do next? Start with one of these.'],
    ['pr-topics', 'Your topics', 'How far you are in each topic. Select one to see its problems.'],
    ['pr-list', 'Problem list', 'Pick a problem to solve it. The first full solve of each one earns XP.'],
  ],
  author: [
    ['ed-title', 'Title', 'Start with a short, clear title.'],
    ['ed-placement', 'Where it goes', 'Choose a group, or keep it as a draft so students do not see it yet.'],
    ['ed-statement', 'Statement', 'Describe the task, the input and the output. Use Preview to check how it looks.'],
    ['ed-limits', 'Level and limits', 'Set the languages, the level, and the time and memory limits.'],
    ['ed-tests', 'Test cases', 'Open this tab to add inputs and expected outputs. Samples are shown to whoever solves it; the others stay hidden and are used for grading.'],
    ['ed-guide', 'Writing guide', 'Advice and examples for writing a good problem.'],
    ['ed-save', 'Save', 'Save when you are done.'],
  ],
  't-boards': [
    ['create-board', 'Create a board', 'One board per class. Type a title, press Create, then open the board from the list below.'],
    ['nav-bank', 'Problem bank', 'Keep your own problems here and copy them to any board.'],
    ['user-menu', 'Your account', 'Settings are here. You can also show a page tour again from this menu.'],
  ],
  't-board': [
    ['join-code', 'Share the join code', 'Students type this code to join. The QR code is handy on a projector.'],
    ['board-problems', 'Problems', 'Open this to add problems and manage them.'],
    ['board-view', 'Follow the class', 'Watch progress live, as a wall of cards or as a grid.'],
    ['board-settings', 'Board settings', 'Exam settings, lecturing mode, live code and the plagiarism check are here.'],
  ],
  't-problems': [
    ['add-problem', 'Add a problem', 'Write a new one. Without a group it starts as a draft, which students cannot see until you show it.'],
    ['publish', 'Show it to students', 'A draft is hidden from students. This button shows a problem to them, or hides it again. A problem in a draft group stays hidden until the group is shown too.'],
    ['from-bank', 'From the bank', 'Copy a problem from your bank or the public bank.'],
    ['add-group', 'Groups', 'Put problems into a session, with its own schedule and exam settings.'],
  ],
};

export function tourFor(path, teacher = false) {
  if (path === '/practice') return 'practice';
  if (/^\/(bank|boards\/[^/]+\/problems)\/(new|[^/]+\/edit)$/.test(path)) return 'author';
  if (path === '/boards') return teacher ? 't-boards' : 'boards';
  if (/^\/boards\/[^/]+$/.test(path)) return teacher ? 't-board' : 'board';
  if (teacher) return /^\/boards\/[^/]+\/problems$/.test(path) ? 't-problems' : null;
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
