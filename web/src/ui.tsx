import { CircleCheck, CircleX, type LucideIcon } from 'lucide-react';
import { cloneElement, createContext, useContext, useEffect, useId, useRef, useState, type FormEvent, type ReactElement, type ReactNode } from 'react';
import { ApiError, type Me, type Role, type Text } from './api';
import { messages, translate, type Key, type Lang } from './messages';

const locale = { en: 'en-GB', bn: 'bn-BD' } as const;
const zone = 'Asia/Dhaka';

export function words(lang: Lang) {
  const number = new Intl.NumberFormat(locale[lang], { maximumFractionDigits: 1 });
  const percent = new Intl.NumberFormat(locale[lang], { style: 'percent', maximumFractionDigits: 0 });
  const money = new Intl.NumberFormat(locale[lang], { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  const n = (v: number) => number.format(v);
  return {
    lang,
    n,
    percent: (v: number) => percent.format(v),
    taka: (paisa: number) => `৳${money.format(paisa / 100)}`,
    text: (t: Text) => (lang === 'bn' ? t.bn || t.en : t.en),
    /** Numbers in a sentence follow the language too, so Bangla text gets Bangla digits. */
    t: (key: Key, values: Record<string, string | number> = {}) => translate(lang, key, Object.fromEntries(Object.entries(values).map(([k, v]) => [k, typeof v === 'number' ? n(v) : v]))),
    time: (at: string) => new Intl.DateTimeFormat(locale[lang], { hour: '2-digit', minute: '2-digit', hour12: false, timeZone: zone }).format(new Date(at)),
    clock: (hhmm: string) => hhmm.split(':').map((p) => new Intl.NumberFormat(locale[lang], { minimumIntegerDigits: 2 }).format(Number(p))).join(':'),
    day: (date: string) => new Intl.DateTimeFormat(locale[lang], { day: 'numeric', month: 'short', timeZone: zone }).format(new Date(date.length === 10 ? `${date}T00:00:00+06:00` : date)),
    /** The time today, the day and time otherwise. */
    moment: (at: string) => new Intl.DateTimeFormat(locale[lang], { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit', hour12: false, timeZone: zone }).format(new Date(at)),
    month: (y: number, m: number) => new Intl.DateTimeFormat(locale[lang], { month: 'long', year: 'numeric', timeZone: 'UTC' }).format(Date.UTC(y, m - 1, 1)),
    error: (e: ApiError) => {
      const key = `error.${e.code}`;
      const digits = Object.fromEntries(e.values.map((v, i) => [i, /^\d+$/.test(v) ? n(Number(v)) : v]));
      return translate(lang, key in messages ? (key as Key) : 'error.unknown', digits);
    },
  };
}
type Words = ReturnType<typeof words>;
type App = { w: Words; me: Me | null; setLang: (l: Lang) => void };
export const AppContext = createContext<App>(null!);
export const useWords = () => useContext(AppContext).w;
export const useMe = () => useContext(AppContext).me!;
/** The server decides. This only keeps buttons away from people they would not work for. */
export const can = (me: Me, ...roles: Role[]) => me.role === 'manager' || roles.includes(me.role);
export const useCan = (...roles: Role[]) => can(useMe(), ...roles);

export function Loaded<T>({ from, children }: { from: { data?: T; error?: ApiError; reload: () => void }; children: (data: T) => ReactNode }) {
  const w = useWords();
  if (from.data) return children(from.data);
  if (from.error) return <div className="empty" role="alert"><p>{w.error(from.error)}</p><button className="btn" onClick={from.reload}>{w.t('common.retry')}</button></div>;
  return <p className="empty" aria-busy="true">{w.t('common.loading')}…</p>;
}

/** Runs a change once at a time and keeps what went wrong next to the button that caused it. */
export function useAction() {
  const w = useWords();
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState<{ ok: boolean; text: string } | null>(null);
  const run = async (work: () => Promise<string | void | unknown>) => {
    if (busy) return;
    setBusy(true); setNote(null);
    try { const text = await work(); if (typeof text === 'string' && text) setNote({ ok: true, text }); }
    catch (e) { setNote({ ok: false, text: w.error(e instanceof ApiError ? e : new ApiError('unknown')) }); }
    finally { setBusy(false); }
  };
  return { busy, run, clear: () => setNote(null), note: <p className={`note ${note?.ok ? 'good' : 'bad'}`} role="status">{note && <>{note.ok ? <CircleCheck /> : <CircleX />}{note.text}</>}</p> };
}
export const submit = (work: () => void) => (e: FormEvent) => { e.preventDefault(); work(); };

/** Ties label and hint to the control by id. A label wrapped around a dropdown would read out all of its options. */
export function Field({ label, hint, children }: { label: string; hint?: string; children: ReactElement<{ id?: string; 'aria-describedby'?: string }> }) {
  const id = useId();
  return <div className="field"><label htmlFor={id}>{label}</label>{cloneElement(children, { id, 'aria-describedby': hint ? `${id}-hint` : undefined })}{hint && <small id={`${id}-hint`}>{hint}</small>}</div>;
}
export function NumberInput({ value, onChange, ...rest }: { value: number; onChange: (v: number) => void } & Omit<React.InputHTMLAttributes<HTMLInputElement>, 'value' | 'onChange'>) {
  // An emptied box stays empty while typing instead of jumping to 0.
  return <input type="number" inputMode="numeric" min={0} {...rest} value={Number.isNaN(value) ? '' : value} onChange={(e) => onChange(e.target.valueAsNumber)} onBlur={() => Number.isNaN(value) && onChange(Number(rest.min ?? 0))} />;
}
export function Figure({ label, value, more, tone }: { label: string; value: ReactNode; more?: ReactNode; tone?: 'good' | 'bad' }) {
  return <div className="figure"><dt>{label}</dt><dd className={tone}>{value}</dd>{more && <small>{more}</small>}</div>;
}
export function Tag({ tone, icon: Icon, children }: { tone: 'good' | 'warn' | 'bad' | 'plain'; icon: LucideIcon; children: ReactNode }) {
  return <span className={`tag ${tone}`}><Icon />{children}</span>;
}
export function Head({ title, lead, children }: { title: ReactNode; lead?: ReactNode; children?: ReactNode }) {
  return <header className="head"><div><h1>{title}</h1>{lead && <p>{lead}</p>}</div>{children && <div className="actions">{children}</div>}</header>;
}
export function Dialog({ title, onClose, children, wide }: { title: string; onClose: () => void; children: ReactNode; wide?: boolean }) {
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => { ref.current?.showModal(); }, []);
  return <dialog ref={ref} className={wide ? 'wide' : undefined} onClose={onClose} aria-label={title}><h2>{title}</h2>{children}</dialog>;
}
