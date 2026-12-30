import { Hourglass } from 'lucide-react';
import { useState } from 'react';
import { useApi, type Balance as Plan, type Style } from '../api';
import type { Key } from '../messages';
import { Field, Figure, Head, Loaded, useWords } from '../ui';

export function Balance() {
  const w = useWords();
  const styles = useApi<Style[]>('/styles');
  const [picked, setPicked] = useState(0);
  const [people, setPeople] = useState(20);
  const id = picked || styles.data?.[0]?.id;
  const plan = useApi<Plan>(id ? `/styles/${id}/balance?operators=${people}` : null);
  return <><Head title={w.t('balance.title')} lead={w.t('balance.lead')} />
    <section className="card grid">
      <Field label={w.t('new.style')}><select value={id} onChange={(e) => setPicked(Number(e.target.value))}>{styles.data?.map((s) => <option key={s.id} value={s.id}>{s.code} {w.text(s.name)}</option>)}</select></Field>
      <Field label={`${w.t('balance.people')}: ${w.n(people)}`}><input type="range" min={3} max={60} value={people} onChange={(e) => setPeople(Number(e.target.value))} /></Field>
    </section>
    <Loaded from={plan}>{(p) => { const top = Math.max(...p.stations.map((s) => s.piecesPerHour)); return <>
      <dl className="figures"><Figure label={w.t('balance.perHour')} value={w.n(Math.floor(p.piecesPerHour))} /><Figure label={w.t('balance.efficiency')} value={w.percent(p.efficiency)} /><Figure label={w.t('balance.smv')} value={w.n(p.smv)} /></dl>
      <section className="card"><h2>{w.t('balance.capacity')}</h2><ul className="stations">{p.stations.map((s, i) => <li key={i} className={s.bottleneck ? 'slow' : ''}>
        <div><b>{s.operations.map(w.text).join(' + ')}</b><small>{w.t(`machine.${s.machine}` as Key)}</small></div>
        <span className="seats" role="img" aria-label={`${w.t('balance.people')}: ${w.n(s.operators)}`}>{Array.from({ length: s.operators }, (_, k) => <i key={k} />)}</span>
        <div className="track"><i style={{ width: `${(s.piecesPerHour / top) * 100}%` }} /></div><b className="num">{w.n(Math.floor(s.piecesPerHour))}</b><small>{s.bottleneck && <><Hourglass />{w.t('line.slowest')}</>}</small>
      </li>)}</ul></section></>; }}</Loaded></>;
}
