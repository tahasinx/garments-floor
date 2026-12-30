import { CalendarRange, ChartNoAxesColumn, ChevronRight, ClipboardList, Gauge, PackageCheck, Scissors, Shirt, ShieldCheck, Wallet, Wrench, type LucideIcon } from 'lucide-react';
import type { ReactNode } from 'react';
import { Link } from 'react-router';
import { useApi, type Floor, type Order, type Overview, type Role } from '../api';
import type { Key } from '../messages';
import { Tile, type Part } from '../Shell';
import { can, Head, Loaded, useMe, useWords } from '../ui';
import { Pace } from './Floor';
import { RiskTag } from './Orders';

function Kpi({ icon, part, label, value, note }: { icon: LucideIcon; part: Part; label: string; value: ReactNode; note: ReactNode }) {
  return <div className="kpi card"><Tile part={part} icon={icon} /><p>{label}</p><strong>{value}</strong><small>{note}</small></div>;
}

/** Round steps for the axis, so its labels stay easy to read. */
function scale(max: number) {
  const unit = 10 ** Math.floor(Math.log10(Math.max(max, 1)));
  const step = [0.25, 0.5, 1, 2, 2.5].map((m) => m * unit).find((s) => max / s <= 4) ?? unit * 2.5;
  const ticks = Math.max(1, Math.ceil(max / step));
  return { step, ticks, top: step * ticks };
}

function DailyOutput({ days }: { days: Overview['days'] }) {
  const w = useWords();
  const { step, ticks, top } = scale(Math.max(4, ...days.map((d) => d.made)));
  return <section className="card"><div className="card-top"><div><h2>{w.t('dash.output')}</h2><p>{w.t('dash.outputHint')}</p></div></div>
    <div className="chart">
      <div className="axis" aria-hidden="true">{Array.from({ length: ticks + 1 }, (_, i) => <span key={i}>{w.n(step * i)}</span>)}</div>
      <div className="cols" style={{ '--ticks': ticks } as React.CSSProperties}>{days.map((d) => {
        const name = d.today ? w.t('dash.today') : w.day(d.day);
        return <button key={d.day} className={d.today ? 'now' : ''} aria-label={`${name}: ${w.t('cut.pieces', { n: d.made })}`}><i style={{ height: `${(d.made / top) * 100}%` }} />
          <span className="tip" aria-hidden="true"><b>{name}</b>{d.lines.map((l) => <span key={l.line.en}>{w.text(l.line)}<b>{w.n(l.made)}</b></span>)}<span>{w.t('order.total')}<b>{w.n(d.made)}</b></span></span></button>;
      })}</div>
      <div className="ends" aria-hidden="true">{days.map((d) => <span key={d.day}>{d.today ? w.t('dash.today') : w.day(d.day)}</span>)}</div>
    </div></section>;
}

export function Dashboard() {
  const w = useWords();
  const me = useMe();
  const page = useApi<Overview>('/overview', ['line', 'orders', 'quality']);
  const orders = useApi<Order[]>('/orders', ['orders', 'line']);
  const floor = useApi<Floor>('/floor', ['line']);
  return <Loaded from={page}>{(o) => {
    const x = o.waiting;
    const month = o.now.slice(0, 7).split('-').map(Number);
    const tasks = ([
      ['supervisor', x.stoppedLines, 'dash.stopped', '/floor', ChartNoAxesColumn, 'floor'],
      ['cutting', x.coloursToPlan, 'dash.toPlan', '/orders', ClipboardList, 'order'],
      ['cutting', x.laysToCut, 'dash.toCut', '/orders', Scissors, 'cut'],
      ['supervisor', x.piecesToFinish, 'dash.toFinish', '/orders', Shirt, 'order'],
      ['supervisor', x.piecesToPack, 'dash.toPack', '/orders', PackageCheck, 'order'],
      ['manager', x.ordersToSchedule, 'dash.toSchedule', '/planning', CalendarRange, 'order'],
      ['supervisor', x.machinesToService, 'dash.toService', '/machines', Wrench, 'cut'],
      ['quality', x.piecesToRepair, 'dash.toRepair', '/quality', Wrench, 'quality'],
      ['quality', x.piecesToInspect, 'dash.toInspect', '/quality', ShieldCheck, 'quality'],
    ] as [Role, number, Key, string, LucideIcon, Part][]).filter(([role, n]) => n > 0 && can(me, role));
    const risky = orders.data?.filter((r) => r.risk === 'late' || r.risk === 'tight' || r.risk === 'stalled').length;
    return <>
      <Head title={w.t('nav.dashboard')} lead={<>{w.day(o.now)}, {w.time(o.now)}</>} />
      {o.people === 0 && can(me) && <section className="card start"><div><h2>{w.t('dash.start')}</h2><p className="soft">{w.t('dash.startText')}</p></div><Link className="btn main" to="/settings/lines">{w.t('nav.settings')}<ChevronRight /></Link></section>}
      <div className="kpis">
        <Kpi icon={Shirt} part="floor" label={w.t('dash.made')} value={w.n(o.made)} note={w.t('line.target', { n: o.targetNow })} />
        <Kpi icon={Gauge} part="balance" label={w.t('dash.efficiency')} value={w.percent(o.efficiency)} note={w.t('dash.present', { n: o.present, all: o.people })} />
        <Kpi icon={ShieldCheck} part="quality" label={w.t('dash.faults')} value={w.n(o.faultsPerHundred)} note={w.t('dash.faultsToday', { n: o.faults })} />
        <Kpi icon={ClipboardList} part="order" label={w.t('dash.risk')} value={risky === undefined ? '–' : w.n(risky)} note={w.t('dash.ofOrders', { n: orders.data?.length ?? 0 })} />
      </div>
      <div className="two-one">
        <div className="pile-up">
          <DailyOutput days={o.days} />
          <section className="card"><div className="card-top"><h2>{w.t('dash.orders')}</h2><Link className="btn" to="/orders">{w.t('dash.allOrders')}<ChevronRight /></Link></div>
            <Loaded from={orders}>{(list) => list.length === 0 ? <p className="soft">{w.t('set.none')}</p> : <div className="scroll framed"><table><thead><tr><th>{w.t('orders.order')}</th><th>{w.t('new.buyer')}</th><th>{w.t('orders.ship')}</th><th>{w.t('stage.packed')}</th><th>{w.t('dash.status')}</th></tr></thead>
              <tbody>{list.map((r) => <tr key={r.id}><td><Link to={`/orders/${r.id}`}><b>{r.number}</b></Link></td><td>{r.buyer}<small>{w.text(r.style)}</small></td><td>{w.day(r.shipOn)}</td>
                <td className="progress"><div className="track"><i style={{ width: `${(r.packed / r.pieces) * 100}%` }} /></div><small>{w.t('dash.packed', { n: r.packed, all: r.pieces })}</small></td><td><RiskTag risk={r.risk} /></td></tr>)}</tbody></table></div>}</Loaded></section>
        </div>
        <div className="pile-up">
          <section className="card"><h2>{w.t('dash.waiting')}</h2><ul className="list">
            {tasks.map(([, n, key, to, icon, part]) => <li key={key}><Tile part={part} icon={icon} /><Link to={to}>{w.t(key, { n })}</Link><ChevronRight /></li>)}
            {can(me, 'accounts') && <li><Tile part="pay" icon={Wallet} /><Link to="/pay">{w.t('dash.payday', { month: w.month(month[0]!, month[1]!) })}</Link><ChevronRight /></li>}
            {tasks.length === 0 && !can(me, 'accounts') && <li className="soft">{w.t('dash.nothing')}</li>}
          </ul></section>
          <section className="card"><h2>{w.t('dash.lines')}</h2><Loaded from={floor}>{(f) => <ul className="list lines-now">{f.lines.map((l) => <li key={l.id}><div><Link to={`/lines/${l.id}`}><b>{w.text(l.name)}</b></Link><small>{l.style && w.text(l.style)}</small></div><Pace line={l} now={f.now} /></li>)}</ul>}</Loaded></section>
        </div>
      </div>
    </>;
  }}</Loaded>;
}
