import { ArrowLeft, CircleCheck, CircleX, LogOut, Printer, Shirt } from 'lucide-react';
import { useEffect } from 'react';
import { Link, Outlet, useParams } from 'react-router';
import { useApi, type PortalDetail, type PortalOrder } from '../api';
import { Preferences } from '../Preferences';
import { Figure, Head, Loaded, Tag, useMe, useWords } from '../ui';
import { RiskTag, Stages } from './Orders';

/** Buyers have a page of their own: no menu of the factory, and no live connection to it. */
export function PortalShell({ signOut }: { signOut: () => void }) {
  const w = useWords();
  const me = useMe();
  return <div className="portal"><header className="portal-top"><Link className="brand" to="/portal"><span className="mark"><Shirt /></span><b>{me.factory || w.t('app.name')}</b></Link><span className="gap" /><Preferences /><button className="btn quiet" onClick={signOut}><LogOut />{w.t('nav.signOut')}</button></header><main><Outlet /></main></div>;
}

function useFresh(reload: () => void) {
  useEffect(() => { const timer = setInterval(reload, 60_000); return () => clearInterval(timer); }, [reload]);
}

export function PortalOrders() {
  const w = useWords();
  const page = useApi<PortalOrder[]>('/portal/orders');
  useFresh(page.reload);
  return <><Head title={w.t('portal.title')} lead={w.t('portal.lead')} /><Loaded from={page}>{(list) => list.length === 0 ? <p className="empty">{w.t('portal.none')}</p> : <ul className="orders">{list.map((o) => <li key={o.id} className="card">
    <div className="order-name"><h2><Link to={`/portal/orders/${o.id}`}>{o.number}</Link></h2><p>{w.text(o.style)}</p><p>{w.t('cut.pieces', { n: o.pieces })}</p></div><Stages order={o} />
    <dl className="dates"><div><dt>{w.t('orders.ship')}</dt><dd>{w.day(o.shipOn)}</dd></div><div><dt>{w.t('orders.ready')}</dt><dd>{o.readyOn ? w.day(o.readyOn) : '–'}</dd></div></dl><RiskTag risk={o.risk} /></li>)}</ul>}</Loaded></>;
}

export function PortalOrderPage() {
  const w = useWords();
  const { id } = useParams();
  const page = useApi<PortalDetail>(`/portal/orders/${id}`);
  useFresh(page.reload);
  return <><Link className="back" to="/portal"><ArrowLeft />{w.t('portal.title')}</Link><Loaded from={page}>{({ order: o, colours, reports, factory }) => { const sizes = [...new Set(colours.flatMap((c) => c.sizes.map((s) => s.size)))]; return <>
    <Head title={o.number} lead={w.text(o.style)}><RiskTag risk={o.risk} />{reports.length > 0 && <button className="btn" onClick={() => print()}><Printer />{w.t('portal.print')}</button>}</Head>
    <dl className="figures"><Figure label={w.t('stage.ordered')} value={w.n(o.pieces)} /><Figure label={w.t('orders.shipDate')} value={w.day(o.shipOn)} /><Figure label={w.t('orders.ready')} value={o.readyOn ? w.day(o.readyOn) : '–'} /><Figure label={w.t('portal.passed')} value={w.n(o.passed)} more={w.t('cut.pieces', { n: o.packed }) + ' ' + w.t('stage.packed').toLowerCase()} /></dl>
    <section className="card no-print"><h2>{w.t('orders.progress')}</h2><Stages order={o} /></section>
    <section className="card no-print"><h2>{w.t('order.sizes')}</h2><div className="scroll"><table><thead><tr><th>{w.t('bundle.colour')}</th>{sizes.map((s) => <th key={s} className="num">{s}</th>)}<th className="num">{w.t('order.total')}</th></tr></thead><tbody>{colours.map((c) => <tr key={c.colour.en}><td><span className="with-icon"><i className="swatch small-swatch" style={{ background: c.swatch }} />{w.text(c.colour)}</span></td>{sizes.map((s) => <td key={s} className="num">{w.n(c.sizes.find((x) => x.size === s)?.pieces ?? 0)}</td>)}<td className="num"><b>{w.n(c.sizes.reduce((a, s) => a + s.pieces, 0))}</b></td></tr>)}</tbody></table></div></section>
    <section className="card reports"><h2>{w.t('portal.reports')}</h2><p className="soft">{factory && `${factory}. `}{w.t('portal.standard')}</p>{reports.length === 0 ? <p className="soft">{w.t('portal.noReports')}</p> : <ul>{reports.map((r) => <li key={r.id}><div className="between"><div><b>{w.day(r.at)}</b><small>{w.t('quality.checked', { n: r.sample, lot: r.lot })}. {w.t('portal.by', { name: r.inspector })}</small></div>{r.passed ? <Tag tone="good" icon={CircleCheck}>{w.t('quality.passed')}</Tag> : <Tag tone="bad" icon={CircleX}>{w.t('quality.failed')}</Tag>}</div>
      <dl className="facts">{([['quality.critical', r.critical, 0], ['quality.major', r.major, r.majorAccept], ['quality.minor', r.minor, r.minorAccept]] as const).map(([k, n, max]) => <div key={k}><dt>{w.t(k)}</dt><dd className={n > max ? 'bad' : ''}>{w.t('portal.found', { n, max })}</dd></div>)}</dl></li>)}</ul>}</section>
  </>; }}</Loaded></>;
}
