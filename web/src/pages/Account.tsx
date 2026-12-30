import { Shirt } from 'lucide-react';
import { useState } from 'react';
import { call, type Me } from '../api';
import { Preferences } from '../Preferences';
import { Field, Head, submit, useAction, useWords } from '../ui';

export function Password() {
  const w = useWords();
  const [form, setForm] = useState({ current: '', next: '' });
  const { busy, run, note } = useAction();
  return <><Head title={w.t('pass.title')} /><section className="card narrow"><form onSubmit={submit(() => run(async () => { await call('POST', '/auth/password', form); setForm({ current: '', next: '' }); return w.t('pass.saved'); }))}>
    <Field label={w.t('pass.current')}><input type="password" autoComplete="current-password" required value={form.current} onChange={(e) => setForm({ ...form, current: e.target.value })} /></Field>
    <Field label={w.t('set.newPassword')} hint={w.t('setup.passwordHint')}><input type="password" autoComplete="new-password" minLength={10} required value={form.next} onChange={(e) => setForm({ ...form, next: e.target.value })} /></Field>
    <button className="btn main" disabled={busy}>{w.t('order.save')}</button>{note}</form></section></>;
}

export function Setup({ onDone }: { onDone: (me: Me) => void }) {
  const w = useWords();
  const [form, setForm] = useState({ factoryName: '', name: '', email: '', password: '' });
  const { busy, run, note } = useAction();
  const set = (key: keyof typeof form) => (e: { target: { value: string } }) => setForm({ ...form, [key]: e.target.value });
  return <main className="login setup"><section className="entry"><div className="between"><span className="brand"><span className="mark"><Shirt /></span><b>{w.t('app.name')}</b></span><div className="actions tight"><Preferences /></div></div>
    <div className="entry-body"><div><h1>{w.t('setup.title')}</h1><p className="soft">{w.t('setup.lead')}</p></div><form onSubmit={submit(() => run(async () => onDone(await call<Me>('POST', '/setup', form))))}>
      <Field label={w.t('setup.factory')}><input required maxLength={100} value={form.factoryName} onChange={set('factoryName')} /></Field>
      <Field label={w.t('setup.name')}><input required maxLength={100} autoComplete="name" value={form.name} onChange={set('name')} /></Field>
      <Field label={w.t('login.email')}><input type="email" required autoComplete="username" value={form.email} onChange={set('email')} /></Field>
      <Field label={w.t('login.password')} hint={w.t('setup.passwordHint')}><input type="password" required minLength={10} autoComplete="new-password" value={form.password} onChange={set('password')} /></Field>
      <button className="btn main" disabled={busy}>{w.t('setup.submit')}</button>{note}</form></div><span /></section></main>;
}
