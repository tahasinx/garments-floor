import { CircleAlert, CircleCheck, CircleDashed, CirclePause, Clock, Plus } from 'lucide-react';
import { Link } from 'react-router';
import { useApi, type Order } from '../api';
import { Head, Loaded, Tag, useCan, useWords } from '../ui';

const looks = { onTime: ['good', CircleCheck], tight: ['warn', Clock], late: ['bad', CircleAlert], stalled: ['bad', CirclePause] } as const;
export function RiskTag({ risk }: { risk: Order['risk'] }) {
  const w = useWords();
  if (!risk) return <Tag tone="plain" icon={CircleDashed}>{w.t('risk.none')}</Tag>;
  const [tone, icon] = looks[risk];
  return <Tag tone={tone} icon={icon}>{w.t(`risk.${risk}`)}</Tag>;
}
const stages = ['cut', 'sewn', 'finished', 'packed'] as const;
export function Stages({ order: o }: { order: Pick<Order, 'pieces' | (typeof stages)[number]> }) {
  const w = useWords();
  return <dl className="stages">{stages.map((s) => <div key={s}><dt>{w.t(`stage.${s}`)}</dt><dd>{w.n(o[s])}</dd><div className="track"><i style={{ width: `${(o[s] / o.pieces) * 100}%` }} /></div></div>)}</dl>;
}

export function Orders() {
  const w = useWords();
  const canAdd = useCan();
  const orders = useApi<Order[]>('/orders', ['orders', 'line']);
  return <><Head title={w.t('orders.title')}>{canAdd && <Link className="btn main" to="/orders/new"><Plus />{w.t('orders.new')}</Link>}</Head>
    <Loaded from={orders}>{(list) => <ul className="orders">{list.map((o) => <li key={o.id} className="card">
      <div className="order-name"><h2><Link to={`/orders/${o.id}`}>{o.number}</Link></h2><p>{o.buyer}, {w.text(o.style)}</p><p>{w.t('cut.pieces', { n: o.pieces })}</p></div>
      <Stages order={o} />
      <dl className="dates"><div><dt>{w.t('orders.ship')}</dt><dd>{w.day(o.shipOn)}</dd></div><div><dt>{w.t('orders.ready')}</dt><dd>{o.readyOn ? w.day(o.readyOn) : '–'}</dd></div></dl>
      <RiskTag risk={o.risk} />
    </li>)}</ul>}</Loaded></>;
}
