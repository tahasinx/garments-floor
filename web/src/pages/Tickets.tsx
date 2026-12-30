import { ArrowLeft, Printer } from 'lucide-react';
import { toString as qr } from 'qrcode';
import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router';
import { useApi, type Ticket } from '../api';
import { Head, Loaded, useWords } from '../ui';

function Code({ value }: { value: string }) {
  const [src, setSrc] = useState('');
  useEffect(() => { void qr(value, { type: 'svg', margin: 0 }).then((svg) => setSrc(`data:image/svg+xml,${encodeURIComponent(svg)}`)); }, [value]);
  return src ? <img src={src} alt={value} width={84} height={84} /> : <span className="qr" />;
}

export function Tickets() {
  const w = useWords();
  const { id, lay } = useParams();
  const tickets = useApi<Ticket[]>(`/orders/${id}/lays/${lay}/tickets`);
  return <><Link className="back" to={`/orders/${id}`}><ArrowLeft />{w.t('common.back')}</Link>
    <Loaded from={tickets}>{(list) => <>
      <Head title={w.t('tickets.title')} lead={list[0] && <>{list[0].orderNumber}, {w.text(list[0].colour)}, {w.t('cut.lay', { n: list[0].lay })}</>}><button className="btn main" onClick={() => print()}><Printer />{w.t('tickets.print')}</button></Head>
      <ul className="tickets">{list.map((t) => <li key={t.code}><Code value={t.code} /><div><Link to={`/scan/${t.code}`}><b>{t.code}</b></Link><p><strong>{t.size}</strong> {w.t('cut.pieces', { n: t.pieces })}</p><p>{t.orderNumber}, {w.text(t.colour)}</p><p>{w.t('bundle.roll')} {t.roll}, {w.t('bundle.shade')} {t.shade}</p></div></li>)}</ul>
    </>}</Loaded></>;
}
