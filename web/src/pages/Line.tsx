import { ArrowLeft, CirclePause, CirclePlay } from 'lucide-react';
import { useState } from 'react';
import { Link, useParams } from 'react-router';
import { call, useApi, type Hour, type LineDetail } from '../api';
import { LineStrip } from '../LineStrip';
import type { Key } from '../messages';
import { Dialog, Figure, Head, Loaded, useAction, useCan, useWords } from '../ui';
import { Pace } from './Floor';

const reasons = ['machine', 'material', 'power', 'quality', 'changeover', 'absence'];

function Hours({ hours }: { hours: Hour[] }) {
  const w = useWords();
  const top = Math.max(1, ...hours.flatMap((h) => [h.made, h.target])) * 1.12;
  return <figure className="hours"><div className="plot">{hours.map((h) => <div key={h.from} className={h.current ? 'current' : h.made < h.target ? 'under' : ''} tabIndex={0}
    title={`${w.clock(h.from)}: ${w.n(h.made)} (${w.t('line.targetWord')} ${w.n(h.target)})`}>
    <div className="col"><i style={{ height: `${(h.made / top) * 100}%` }}><b>{w.n(h.made)}</b></i><s style={{ bottom: `${(h.target / top) * 100}%` }} /></div>
    <span>{w.clock(h.from)}{h.current && <small>{w.t('line.now')}</small>}</span>
  </div>)}</div>
    <figcaption><i className="key bar" />{w.t('line.pieces')} <i className="key dash" />{w.t('line.targetWord')}</figcaption></figure>;
}

export function Line() {
  const w = useWords();
  const { id } = useParams();
  const canRun = useCan('supervisor');
  const [asking, setAsking] = useState(false);
  const { busy, run, note } = useAction();
  const page = useApi<LineDetail>(`/lines/${id}`, ['line'], Number(id));
  const change = (method: string, path: string, body?: unknown) => run(async () => page.set(await call<LineDetail>(method, path, body)));
  return <Loaded from={page}>{({ line: l, balancedPerHour, people, stoppages }) => {
    const now = l.stopped && stoppages[0] ? new Date(Date.parse(l.stopped.from) + stoppages[0].minutes * 60000).toISOString() : new Date().toISOString();
    return <>
      <Link className="back" to="/floor"><ArrowLeft />{w.t('floor.title')}</Link>
      <Head title={w.text(l.name)} lead={<>{w.text(l.style)}, {l.buyer} {l.orderNumber}</>}>
        <Pace line={l} now={now} />
        {canRun && (l.stopped
          ? <button className="btn main" disabled={busy} onClick={() => change('POST', `/lines/${id}/resume`)}><CirclePlay />{w.t('line.resume')}</button>
          : <button className="btn danger" onClick={() => setAsking(true)}><CirclePause />{w.t('line.stop')}</button>)}
      </Head>
      {note}
      <dl className="figures">
        <Figure label={w.t('line.made')} value={w.n(l.made)} more={w.t('line.target', { n: l.targetNow })} />
        <Figure label={w.t('line.efficiency')} value={w.percent(l.efficiency)} more={<>{w.t('line.running')} {w.percent(l.efficiencyRunning)}</>} />
        <Figure label={w.t('line.lost')} value={w.t('line.minutes', { n: l.stoppedMinutes })} />
        <Figure label={w.t('line.best')} value={balancedPerHour === null ? '–' : w.n(Math.floor(balancedPerHour))} more={w.t('line.bestHint')} />
      </dl>
      <section className="card"><h2>{w.t('line.steps')}</h2><LineStrip steps={l.steps} stopped={!!l.stopped} /></section>
      <div className="split">
        <section className="card"><h2>{w.t('line.hourly')}</h2><Hours hours={l.hours} /></section>
        <section className="card"><h2>{w.t('line.stops')}</h2>
          {stoppages.length === 0 ? <p className="soft">{w.t('line.noStops')}</p> : <ul className="rows">{stoppages.map((s) => <li key={s.from}><div><b>{w.t(`stop.${s.reason}` as Key)}</b><small>{w.time(s.from)} – {s.to ? w.time(s.to) : w.t('line.ongoing')}</small></div><span>{w.t('line.minutes', { n: s.minutes })}</span></li>)}</ul>}
        </section>
      </div>
      <section className="card"><h2>{w.t('line.people')}</h2>{canRun && <p className="soft">{w.t('line.peopleHint')}</p>}
        <ul className="people">{people.map((p) => <li key={p.id}><label><input type="checkbox" checked={p.present} disabled={!canRun || busy} onChange={(e) => change('PUT', `/operators/${p.id}/present`, { present: e.target.checked })} /><span><b>{w.text(p.name)}</b><small>{p.code}</small></span></label><span>{w.t('cut.pieces', { n: p.pieces })}</span></li>)}</ul>
      </section>
      {asking && <Dialog title={w.t('line.why')} onClose={() => setAsking(false)}>
        <div className="choices">{reasons.map((r) => <button key={r} className="btn" onClick={() => { setAsking(false); void change('POST', `/lines/${id}/stop`, { reason: r }); }}>{w.t(`stop.${r}` as Key)}</button>)}</div>
        <button className="btn quiet" onClick={() => setAsking(false)}>{w.t('common.cancel')}</button>
      </Dialog>}
    </>;
  }}</Loaded>;
}
