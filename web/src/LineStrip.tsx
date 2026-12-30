import { Hourglass } from 'lucide-react';
import type { Step } from './api';
import { useWords } from './ui';

const BUNDLE = 20;
const TALLEST = 9;

/** The line as it stands on the floor: each step with the bundles piled up in front of it, joined by the thread. */
export function LineStrip({ steps, stopped }: { steps: Step[]; stopped?: boolean }) {
  const w = useWords();
  return <ol className={`strip ${stopped ? 'stopped' : ''}`} aria-label={w.t('line.steps')}>
    {steps.map((s, i) => {
      const bundles = Math.ceil(s.waiting / BUNDLE);
      const amount = w.t(i === 0 ? 'line.cutStock' : 'line.waiting', { n: s.waiting });
      return <li key={s.sequence} className={s.slowest ? 'slow' : i === 0 ? 'stock' : ''}>
        <div className="pile" aria-hidden="true">{Array.from({ length: Math.min(bundles, TALLEST) }, (_, k) => <i key={k} />)}</div>
        <span className="needle" aria-hidden="true" />
        <b>{w.text(s.name)}</b>
        <small>{s.slowest && <Hourglass aria-label={w.t('line.slowest')} />}{amount}</small>
      </li>;
    })}
  </ol>;
}
