import { expect, test } from 'vitest';
import { stepsNow, hintFor, EXAMPLE } from '../src/lib/firstProblem';
import { CODE_TEMPLATES } from '../src/lib/templates';

const ok = { compileOk: true, stdout: 'Halo Dunia  \r\n\n' };
const none = { code: '', runOut: null, submissions: [] };

test('each step is true only once it is really done', () => {
  for (const lang of ['c', 'cpp']) expect(stepsNow({ ...none, code: CODE_TEMPLATES[lang] })[0]).toBe(false);
  expect(stepsNow({ ...none, code: '// printf("x")' })[0]).toBe(false);
  expect(stepsNow({ ...none, code: EXAMPLE.c })[0]).toBe(true);
  expect(stepsNow({ ...none, code: EXAMPLE.cpp, runOut: ok })).toEqual([true, true, true, false, false]);
  expect(stepsNow({ ...none, runOut: { compileOk: true, stdout: 'halo dunia' } })).toEqual([false, true, false, false, false]);
  expect(stepsNow({ ...none, submissions: [{ verdict: 'WrongAnswer', score: 0 }] })).toEqual([false, false, false, true, false]);
  expect(stepsNow({ ...none, submissions: [{ verdict: 'Accepted', score: 1 }] })).toEqual([true, true, true, true, true]);
});

test('the advice is about what went wrong last', () => {
  expect(hintFor('run', { runOut: ok, submissions: [] })).toBeNull();
  expect(hintFor('run', { runOut: { compileOk: false }, submissions: [] })).toContain('Compile error');
  expect(hintFor('run', { runOut: { compileOk: true, stdout: 'Halo' }, submissions: [] })).toContain('output is different');
  expect(hintFor('submit', { runOut: ok, submissions: [{ status: 'Done', verdict: 'WrongAnswer' }] })).toContain('Not accepted');
  expect(hintFor('submit', { runOut: null, submissions: [{ status: 'Running', verdict: 'None' }] })).toBeNull();
  expect(hintFor(null, { runOut: null, submissions: [] })).toBeNull();
});
