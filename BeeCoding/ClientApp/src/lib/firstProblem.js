// The guided first solve: a card on the starter problem "Halo Dunia" (BankSeed) that ticks each step once the student has
// really done it. Nothing here grades: "Accepted" is the judge's word.
export const FIRST_TITLE = 'Halo Dunia';
export const EXPECTED = 'Halo Dunia';
export const EXAMPLE = { c: 'printf("Halo Dunia");', cpp: 'cout << "Halo Dunia";' };

// the same leniency as the judge (VerdictEvaluator.Normalize): spaces at line ends and trailing blank lines do not count
const normalize = (s) => (s || '').replace(/\r\n?/g, '\n').split('\n').map((l) => l.trimEnd()).join('\n').replace(/\n+$/, '');
const prints = (code) => /\b(printf|puts)\s*\(|\bcout\s*<</.test((code || '').replace(/\/\*[\s\S]*?\*\/|\/\/.*$/gm, ''));

/** What is true right now, one flag per step: typed, ran, output matches, submitted, accepted. */
export function stepsNow({ code, runOut, submissions }) {
  const accepted = submissions.some((s) => s.verdict === 'Accepted' && s.score >= 1);
  const matched = !!runOut?.compileOk && normalize(runOut.stdout) === EXPECTED;
  // an accepted submission proves every step, also for someone who skipped Run
  return [prints(code), !!runOut, matched, submissions.length > 0, accepted].map((done) => done || accepted);
}

/** One line of advice about the latest thing that went wrong ('run' or 'submit' says which happened last), or null. */
export function hintFor(last, { runOut, submissions }) {
  const compile = 'Compile error: check the semicolon, the quotes and the brackets. The message is in the output box or in your results.';
  if (last === 'run' && runOut) {
    if (!runOut.compileOk) return compile;
    return normalize(runOut.stdout) === EXPECTED ? null : 'The output is different. It must be exactly Halo Dunia: check capital letters and spaces.';
  }
  const s = submissions[0];
  if (last !== 'submit' || s?.status !== 'Done' || s.verdict === 'Accepted') return null;
  return s.verdict === 'CompileError' ? compile : 'Not accepted yet. The output must be exactly Halo Dunia: check capital letters and spaces, then submit again.';
}
