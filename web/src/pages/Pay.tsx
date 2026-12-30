import { ChevronDown, Download } from 'lucide-react';
import { Fragment, useState } from 'react';
import { useApi, type Pay as PayData } from '../api';
import { Field, Figure, Head, Loaded, useWords } from '../ui';

const thisMonth = new Intl.DateTimeFormat('en-CA', { year: 'numeric', month: '2-digit', timeZone: 'Asia/Dhaka' }).format(new Date()).slice(0, 7);

export function Pay() {
  const w = useWords();
  const [month, setMonth] = useState(thisMonth);
  const [open, setOpen] = useState<number | null>(null);
  const [y, m] = month.split('-').map(Number);
  const pay = useApi<PayData>(`/pay/${y}/${m}`);
  const save = (p: PayData) => {
    const cells = [['card', 'name', 'line', 'days', 'pieces', 'earned', 'top_up', 'to_pay'], ...p.rows.map((r) => [r.code, r.name.en, r.line.en, r.days, r.pieces, ...[r.earned, r.topUp, r.total].map((v) => (v / 100).toFixed(2))])];
    const url = URL.createObjectURL(new Blob([cells.map((c) => c.join(',')).join('\r\n')], { type: 'text/csv' }));
    Object.assign(document.createElement('a'), { href: url, download: `pay-${month}.csv` }).click();
    URL.revokeObjectURL(url);
  };
  return <><Head title={w.t('pay.title')} lead={w.t('pay.lead')}><Field label={w.t('pay.month')}><input type="month" value={month} onChange={(e) => e.target.value && setMonth(e.target.value)} /></Field></Head>
    <Loaded from={pay}>{(p) => <><dl className="figures"><Figure label={w.t('pay.all')} value={w.taka(p.total)} more={w.month(p.year, p.month)} /><Figure label={w.t('pay.allTopUp')} value={w.taka(p.topUp)} /></dl>
      <section className="card"><div className="between"><h2>{w.month(p.year, p.month)}</h2><button className="btn" onClick={() => save(p)}><Download />{w.t('pay.download')}</button></div>
        <div className="scroll"><table className="pay"><thead><tr><th>{w.t('pay.operator')}</th><th>{w.t('bundle.line')}</th>{(['days', 'pieces', 'earned', 'topUp', 'total'] as const).map((k) => <th key={k} className="num">{w.t(`pay.${k}`)}</th>)}</tr></thead><tbody>{p.rows.map((r) => <Fragment key={r.operatorId}>
          <tr><td><button className="reveal" aria-expanded={open === r.operatorId} onClick={() => setOpen(open === r.operatorId ? null : r.operatorId)}><ChevronDown /><span><b>{w.text(r.name)}</b> <small>{r.code}</small></span></button></td><td>{w.text(r.line)}</td><td className="num">{w.n(r.days)}</td><td className="num">{w.n(r.pieces)}</td><td className="num">{w.taka(r.earned)}</td><td className="num">{r.topUp ? w.taka(r.topUp) : '–'}</td><td className="num"><b>{w.taka(r.total)}</b></td></tr>
          {open === r.operatorId && <tr className="work"><td colSpan={7}>{r.work.length === 0 ? w.t('pay.none') : <ul>{r.work.map((k) => <li key={k.style + k.operation.en}><b>{w.text(k.operation)}</b><span>{w.t('cut.pieces', { n: k.pieces })}, {w.t('pay.rate', { rate: w.taka(k.paisaPerDozen) })}</span></li>)}</ul>}</td></tr>}
        </Fragment>)}</tbody></table></div></section></>}</Loaded></>;
}
