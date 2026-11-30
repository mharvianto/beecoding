import { test, expect } from '@playwright/test';

async function signIn(page, email = 'teacher@demo.test', password = 'password') {
  await page.goto('/login');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel('Password').fill(password);
  await page.getByLabel('Password').press('Enter');
  if (password === 'password') await page.waitForURL(/\/boards$/);   // the session cookie must exist before the test navigates on
}

// Sign in as the demo teacher with the saved tour answer set first (null = never asked). Done over the API, before the app
// loads, so the app does not reload itself to apply preferences halfway through a test.
async function teacherWithTour(page, tour) {
  const ok = (r) => expect(r.ok()).toBeTruthy();
  ok(await page.request.post('/api/auth/login', { data: { email: 'teacher@demo.test', password: 'password' } }));
  ok(await page.request.put('/api/me/preferences', { data: { values: { 'beecoding.tour': tour } } }));
  await page.goto('/boards');
}

test('a wrong password is refused and the right one lands on Boards', async ({ page }) => {
  await signIn(page, 'teacher@demo.test', 'not-the-password');
  await expect(page.getByRole('alert')).toBeVisible();
  await expect(page).toHaveURL(/\/login/);
  await signIn(page);
  await expect(page).toHaveURL(/\/boards$/);
  await expect(page).toHaveTitle('Boards · BeeCoding');
  await expect(page.getByRole('link', { name: /Demo Board/ })).toBeVisible();   // after "Loading…", not the empty-state card
});

test('the join-code QR dialog traps Tab, closes on Escape and gives focus back', async ({ page }) => {
  await signIn(page);
  await page.goto('/boards/demo-board');
  const open = page.getByRole('button', { name: 'Show QR' });
  await open.focus(); await open.click();
  const dialog = page.getByRole('dialog');
  await expect(dialog).toBeVisible();
  const inside = () => page.evaluate(() => !!document.activeElement?.closest('[role=dialog]'));
  expect(await inside()).toBe(true);
  for (let i = 0; i < 6; i++) await page.keyboard.press('Tab');
  expect(await inside()).toBe(true);
  await page.keyboard.press('Escape');
  await expect(dialog).toBeHidden();
  await expect(open).toBeFocused();
});

test('moving to another page changes the tab title and puts focus on the content', async ({ page }) => {
  await signIn(page);
  await expect(page).toHaveURL(/\/boards$/);
  await page.getByRole('link', { name: 'Practice' }).first().click();
  await expect(page).toHaveTitle('Practice · BeeCoding');
  await expect(page.locator('main#main')).toBeFocused();
});

test('a new student joins the demo board with its code', async ({ page }) => {
  const email = `kid${Date.now()}@test.dev`;
  await page.goto('/register');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel(/^Password/).first().fill('Passw0rd!x1');
  await page.getByLabel(/name/i).first().fill('Budi');
  await page.getByRole('button', { name: /create|register|sign up/i }).click();
  await expect(page).toHaveURL(/\/boards/);
  await page.goto('/join/DEMO01');
  await expect(page).toHaveURL(/\/boards\/demo-board/);
});

test('a new student is offered the page tour once, each page shows its own, and the menu replays it', async ({ page }) => {
  await page.goto('/register');
  await page.getByLabel('Email').fill(`tour${Date.now()}@test.dev`);
  await page.getByLabel(/^Password/).first().fill('Passw0rd!x1');
  await page.getByLabel(/name/i).first().fill('Tia');
  // no AI key in this run: pretend the tutor is on, so its step is part of the tour
  await page.route('**/api/ai/enabled', (r) => r.fulfill({ json: { enabled: true } }));
  await page.getByRole('button', { name: /create|register|sign up/i }).click();
  await page.getByRole('button', { name: 'Start tour' }).click();
  const tour = page.locator('.driver-popover');
  await expect(tour).toContainText('Join your class');
  await page.keyboard.press('Escape');
  await expect(tour).toBeHidden();

  await page.goto('/join/DEMO01');
  await expect(tour).toContainText('Open a problem');   // said yes once: no second question
  await page.keyboard.press('Escape');
  await page.locator('[data-tour=board-problems]').click();
  await page.getByRole('link', { name: 'Solve' }).first().click();
  for (const title of ['Read the problem', 'Write your code', 'Try it first', 'Submit', 'Your results', 'Stuck? Ask for a hint', 'Classmates']) {
    await expect(tour.locator('.driver-popover-title')).toHaveText(title);
    await tour.locator('.driver-popover-next-btn').click();
  }
  await expect(tour).toBeHidden();

  await page.waitForTimeout(1500);   // the preference is pushed to the account after a short delay
  await page.reload();
  await expect(page.locator('[data-tour=editor]')).toBeVisible();
  await page.waitForTimeout(1500);
  await expect(tour).toHaveCount(0);
  await page.getByRole('button', { name: 'Account menu' }).click();
  await page.getByRole('button', { name: 'Show page tour' }).click();
  await expect(tour).toContainText('Read the problem');
});

test('a teacher gets the teacher tour on boards, a board and its problems', async ({ page }) => {
  await teacherWithTour(page, null);
  await page.getByRole('button', { name: 'Start tour' }).click();
  const tour = page.locator('.driver-popover'), title = tour.locator('.driver-popover-title');
  const walk = async (titles) => {
    for (const t of titles) { await expect(title).toHaveText(t); await tour.locator('.driver-popover-next-btn').click(); }
    await expect(tour).toBeHidden();
  };
  await walk(['Create a board', 'Problem bank', 'Your account']);
  await page.goto('/boards/demo-board');
  await walk(['Share the join code', 'Problems', 'Follow the class', 'Board settings']);
  await page.locator('[data-tour=board-problems]').click();
  await walk(['Add a problem', 'Show it to students', 'From the bank', 'Groups']);
});

test('the Practice list and the problem editor have their own tours', async ({ page }) => {
  await teacherWithTour(page, 't-boards');   // already said yes
  const tour = page.locator('.driver-popover'), title = tour.locator('.driver-popover-title');
  const walk = async (titles) => {
    for (const t of titles) { await expect(title).toHaveText(t); await tour.locator('.driver-popover-next-btn').click(); }
    await expect(tour).toBeHidden();
  };
  await page.goto('/practice');
  await expect(title).toHaveText('Find a problem');
  await expect(page.locator('[data-tour=pr-list]')).toBeVisible();
  await page.keyboard.press('Escape');
  await page.goto('/boards/demo-board/problems/new');
  await walk(['Title', 'Where it goes', 'Statement', 'Level and limits', 'Test cases', 'Writing guide', 'Save']);
  await page.evaluate(() => localStorage.setItem('beecoding.tour', 't-boards'));
  await page.goto('/bank/new');
  await walk(['Title', 'Statement', 'Level and limits', 'Test cases', 'Writing guide', 'Save']);   // no placement outside a board
});

test('the admin dashboard lists what needs action and the system status', async ({ page }) => {
  await teacherWithTour(page, 'off');
  await page.goto('/admin');
  await expect(page.getByRole('heading', { name: 'Needs action' })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'System status' })).toBeVisible();
  await expect(page.getByText('Some checks did not answer')).toHaveCount(0);
  await expect(page.getByText('reachable', { exact: true })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Busiest boards today' })).toBeVisible();
  await expect(page.getByText('could not be loaded')).toHaveCount(0);
  for (const [card, tab] of [[/^Problems/, 'problems'], [/^Submissions/, 'submissions']]) {
    await page.getByRole('button', { name: card }).filter({ hasText: /on boards|accepted/ }).click();
    await expect(page).toHaveURL(new RegExp(`/admin/${tab}`));
    await page.goto('/admin');
  }
});

test('a new student is guided from Practice to an accepted Halo Dunia', async ({ page }) => {
  await page.goto('/register');
  await page.getByLabel('Email').fill(`first${Date.now()}@test.dev`);
  await page.getByLabel(/^Password/).first().fill('Passw0rd!x1');
  await page.getByLabel(/name/i).first().fill('Nia');
  await page.getByRole('button', { name: /create|register|sign up/i }).click();
  await expect(page).toHaveURL(/\/boards/);
  await page.goto('/practice');
  await page.getByRole('link', { name: 'Solve your first problem' }).click();
  const guide = page.getByRole('region', { name: 'Your first program' }), done = guide.locator('li[data-done=true]');
  await expect(guide).toBeVisible();
  await expect(done).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Start tour' })).toHaveCount(0);   // no overlay tour on top of the guide

  await page.locator('.monaco-editor .view-line', { hasText: 'return 0' }).click();
  await page.keyboard.press('Home');
  await page.keyboard.press('Home');
  await page.keyboard.press('ArrowUp');
  await page.keyboard.press('End');
  await page.keyboard.type('printf("halo");');
  await expect(done).toHaveCount(1);
  await page.getByRole('button', { name: 'Run', exact: true }).click();
  await expect(guide.getByRole('status')).toContainText('output is different');

  await page.locator('.monaco-editor .view-line', { hasText: 'printf' }).click();   // Run took the focus
  await page.keyboard.press('End');
  for (let i = 0; i < 'halo");'.length; i++) await page.keyboard.press('Backspace');
  await page.keyboard.type('Halo Dunia");');
  await page.getByRole('button', { name: 'Run', exact: true }).click();   // waits out the cool-down: the button is disabled meanwhile
  await expect(done).toHaveCount(3);
  await expect(guide).toContainText('Wait a moment after Run');
  await page.waitForTimeout(2000);   // Run and Submit share the judge's rate limit
  await page.getByRole('button', { name: 'Submit', exact: true }).click();
  await expect(done).toHaveCount(5, { timeout: 20_000 });
  await expect(guide.getByRole('link', { name: 'Pick your next problem' })).toBeVisible();
});

test('the organization dashboard shows today and its Submissions card opens that tab', async ({ page }) => {
  await teacherWithTour(page, 'off');
  const made = await page.request.post('/api/admin-ui/organizations', { data: { name: 'E2E Org', slug: `e2e-org-${Date.now()}` } });
  expect(made.ok()).toBeTruthy();
  const org = await made.json();
  await page.goto(`/org-admin/${org.slug}`);
  await expect(page.getByRole('heading', { name: 'Busiest boards today' })).toBeVisible();
  await expect(page.getByText('could not be loaded')).toHaveCount(0);
  await page.getByRole('button', { name: /^Submissions.*accepted/ }).click();
  await expect(page).toHaveURL(new RegExp(`/org-admin/${org.slug}/submissions`));
});
