import { ArrowLeft, Plus, Trash2 } from 'lucide-react';
import { useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { call, useApi, type OrderDetail, type Style } from '../api';
import { Field, Head, Loaded, NumberInput, submit, useAction, useWords } from '../ui';

type Draft = { en: string; bn: string; swatch: string; pieces: Record<string, number> };
const blank = (): Draft => ({ en: '', bn: '', swatch: '#3f5f8a', pieces: {} });

export function NewOrder() {
  const w = useWords();
  const go = useNavigate();
  const styles = useApi<Style[]>('/styles');
  const [head, setHead] = useState({ number: '', buyer: '', styleId: 0, shipOn: '' });
  const [sizeText, setSizeText] = useState('S, M, L, XL');
  const [colours, setColours] = useState([blank()]);
  const { busy, run, note } = useAction();
  const sizes = [...new Set(sizeText.split(',').map((s) => s.trim()).filter(Boolean))];
  const edit = (i: number, change: Partial<Draft>) => setColours(colours.map((c, k) => (k === i ? { ...c, ...change } : c)));
  return <><Link className="back" to="/orders"><ArrowLeft />{w.t('orders.title')}</Link><Head title={w.t('orders.new')} />
    <Loaded from={styles}>{(list) => <form onSubmit={submit(() => run(async () => {
      const made = await call<OrderDetail>('POST', '/orders', { ...head, styleId: head.styleId || list[0]!.id, colours: colours.map((c) => ({ colour: { en: c.en.trim(), bn: c.bn.trim() }, swatch: c.swatch, sizes: sizes.map((s) => ({ size: s, pieces: c.pieces[s] || 0 })) })) });
      go(`/orders/${made.order.id}`);
    }))}>
      <section className="card grid">
        <Field label={w.t('new.number')}><input required value={head.number} onChange={(e) => setHead({ ...head, number: e.target.value })} /></Field>
        <Field label={w.t('new.buyer')}><input required value={head.buyer} onChange={(e) => setHead({ ...head, buyer: e.target.value })} /></Field>
        <Field label={w.t('new.style')}><select value={head.styleId || list[0]?.id} onChange={(e) => setHead({ ...head, styleId: Number(e.target.value) })}>{list.map((s) => <option key={s.id} value={s.id}>{s.code} {w.text(s.name)}</option>)}</select></Field>
        <Field label={w.t('orders.shipDate')}><input type="date" required value={head.shipOn} onChange={(e) => setHead({ ...head, shipOn: e.target.value })} /></Field>
        <Field label={w.t('new.sizes')}><input required value={sizeText} onChange={(e) => setSizeText(e.target.value)} /></Field>
      </section>
      <h2>{w.t('order.sizes')}</h2>
      {colours.map((c, i) => <section className="card" key={i}><div className="grid">
        <Field label={w.t('new.colourEn')}><input required value={c.en} onChange={(e) => edit(i, { en: e.target.value })} /></Field>
        <Field label={w.t('new.colourBn')}><input value={c.bn} onChange={(e) => edit(i, { bn: e.target.value })} /></Field>
        <Field label={w.t('new.swatch')}><input type="color" value={c.swatch} onChange={(e) => edit(i, { swatch: e.target.value })} /></Field>
      </div><div className="grid small">{sizes.map((s) => <Field key={s} label={s}><NumberInput value={c.pieces[s] ?? 0} onChange={(v) => edit(i, { pieces: { ...c.pieces, [s]: v } })} /></Field>)}</div>
        <div className="between"><b>{w.t('cut.pieces', { n: sizes.reduce((a, s) => a + (c.pieces[s] || 0), 0) })}</b>{colours.length > 1 && <button type="button" className="btn quiet" onClick={() => setColours(colours.filter((_, k) => k !== i))}><Trash2 />{w.t('cut.remove')}</button>}</div>
      </section>)}
      <div className="between"><button type="button" className="btn" onClick={() => setColours([...colours, blank()])}><Plus />{w.t('new.addColour')}</button><button className="btn main" disabled={busy}>{w.t('new.save')}</button></div>{note}
    </form>}</Loaded></>;
}
