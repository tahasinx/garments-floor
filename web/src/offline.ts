import { useEffect, useSyncExternalStore } from 'react';
import { ApiError, call, type Bundle, type Pack } from './api';

/** A scan that has not reached the server yet, or that the server handed back. */
export type Waiting = { id: string; code: string; operatorCode: string; sequence: number; good: number; rejected: number; at: number; by: string; byName: string; error?: string; values?: string[] };
export type Stored = { lineId: number; at: number; people: Pack['people']; count: number };
type ScanInput = Pick<Waiting, 'code' | 'operatorCode' | 'sequence' | 'good' | 'rejected'>;

/** What a bundle looks like after a scan. The same rule the server applies: nobody passes on more than waits there. */
export function applyScan(bundle: Bundle, scan: Omit<ScanInput, 'code'>): Bundle {
  const at = bundle.steps.findIndex((s) => s.sequence === scan.sequence);
  const step = bundle.steps[at];
  if (!step) throw new ApiError('scan.notOnRoute');
  if (!(scan.good >= 0) || !(scan.rejected >= 0) || scan.good + scan.rejected === 0) throw new ApiError('scan.quantity');
  if (scan.good + scan.rejected > step.waiting) throw new ApiError('scan.tooMany', [String(step.waiting)]);
  const steps = bundle.steps.map((s, i) => (i === at ? { ...s, waiting: s.waiting - scan.good - scan.rejected, good: s.good + scan.good, rejected: s.rejected + scan.rejected } : i === at + 1 ? { ...s, waiting: s.waiting + scan.good } : s));
  const next = steps.find((s) => s.waiting > 0)?.sequence ?? null;
  return { ...bundle, steps, next, complete: next === null };
}

const open = () => new Promise<IDBDatabase>((done, fail) => {
  const request = indexedDB.open('garments-floor', 1);
  request.onupgradeneeded = () => { request.result.createObjectStore('scans', { keyPath: 'id' }); request.result.createObjectStore('bundles', { keyPath: 'code' }); request.result.createObjectStore('about'); };
  request.onsuccess = () => done(request.result);
  request.onerror = () => fail(request.error);
});
let connection: Promise<IDBDatabase> | undefined;

/** Runs one transaction and waits until the device has really written it. */
async function use<T>(stores: string[], mode: IDBTransactionMode, work: (t: IDBTransaction) => IDBRequest<T> | void): Promise<T> {
  const db = await (connection ??= open());
  return new Promise((done, fail) => {
    const t = db.transaction(stores, mode);
    const request = work(t);
    t.oncomplete = () => done(request?.result as T);
    t.onerror = t.onabort = () => fail(t.error);
  });
}

let scans: Waiting[] = [];
let stored: Stored | null = null;
const watchers = new Set<() => void>();
async function refresh() {
  scans = (await use<Waiting[]>(['scans'], 'readonly', (t) => t.objectStore('scans').getAll())).sort((a, b) => a.at - b.at);
  stored = (await use<Stored | undefined>(['about'], 'readonly', (t) => t.objectStore('about').get('line'))) ?? null;
  watchers.forEach((w) => w());
}
const watch = (w: () => void) => { watchers.add(w); return () => watchers.delete(w); };
export const useScans = () => useSyncExternalStore(watch, () => scans);
export const useStored = () => useSyncExternalStore(watch, () => stored);

/** Copies a line's open bundles and crew to this device. */
export async function storeLine(lineId: number) {
  const pack = await call<Pack>('GET', `/lines/${lineId}/offline`);
  await use(['bundles', 'about'], 'readwrite', (t) => {
    const bundles = t.objectStore('bundles');
    bundles.clear();
    // Scans that are still waiting here have not been counted by the server yet.
    for (const b of pack.bundles) bundles.put(scans.filter((s) => s.code === b.code && !s.error).reduce((done, s) => { try { return applyScan(done, s); } catch { return done; } }, b));
    t.objectStore('about').put({ lineId, at: Date.now(), people: pack.people, count: pack.bundles.length } satisfies Stored, 'line');
  });
  await refresh();
}

export async function storedBundle(code: string): Promise<Bundle> {
  const bundle = await use<Bundle | undefined>(['bundles'], 'readonly', (t) => t.objectStore('bundles').get(code));
  if (!bundle) throw new ApiError('offline.unknownBundle');
  return bundle;
}

/** Saves a scan: on the server if it can be reached, otherwise on this device. Says which of the two it was. */
export async function saveScan(bundle: Bundle, scan: Omit<ScanInput, 'code'>, me: { email: string; name: { en: string } }): Promise<{ bundle: Bundle; kept: boolean }> {
  const id = crypto.randomUUID();
  // Scans go out in the order they were made. While older ones are waiting, this one waits too.
  if (navigator.onLine && !scans.some((s) => !s.error)) {
    try { return { bundle: await call<Bundle>('POST', `/bundles/${bundle.code}/scans`, { ...scan, id }), kept: false }; }
    catch (e) { if (!(e instanceof ApiError) || e.code !== 'network') throw e; }
  }
  const person = stored?.people.find((p) => p.code.toUpperCase() === scan.operatorCode.trim().toUpperCase());
  if (!person) throw new ApiError('offline.unknownPerson');
  if (bundle.lineId !== null && bundle.lineId !== stored!.lineId) throw new ApiError('scan.otherLine');
  const after: Bundle = { ...applyScan(bundle, scan), lineId: stored!.lineId };
  after.steps = after.steps.map((s) => (s.sequence === scan.sequence && !s.by.some((b) => b.en === person.name.en) ? { ...s, by: [...s.by, person.name] } : s));
  await use(['scans', 'bundles'], 'readwrite', (t) => {
    t.objectStore('scans').put({ ...scan, code: bundle.code, id, at: Date.now(), by: me.email, byName: me.name.en } satisfies Waiting);
    t.objectStore('bundles').put(after);
  });
  await refresh();
  return { bundle: after, kept: true };
}

let sending: Promise<void> | undefined;
/** Sends what is waiting. A scan leaves this device only after the server has said what became of it. */
export function sendScans(email: string): Promise<void> {
  return (sending ??= (async () => {
    for (;;) {
      const batch = scans.filter((s) => s.by === email && !s.error).slice(0, 200);
      if (batch.length === 0) return;
      const answers = await call<{ id: string; status: string; error: string | null; values: string[] }[]>('POST', '/scans/sync',
        batch.map(({ id, code, operatorCode, sequence, good, rejected, at }) => ({ id, code, operatorCode, sequence, good, rejected, ageSeconds: Math.max(0, (Date.now() - at) / 1000) })));
      await use(['scans'], 'readwrite', (t) => {
        const box = t.objectStore('scans');
        for (const a of answers) {
          if (a.status === 'refused') box.put({ ...batch.find((s) => s.id === a.id)!, error: a.error ?? 'unknown', values: a.values });
          else box.delete(a.id);
        }
      });
      await refresh();
    }
  })().finally(() => { sending = undefined; }));
}

export async function forgetScan(id: string) {
  await use(['scans'], 'readwrite', (t) => { t.objectStore('scans').delete(id); });
  await refresh();
}

/** Keeps trying in the background for as long as somebody who may scan is signed in. */
export function useSending(email: string, allowed: boolean) {
  useEffect(() => {
    void refresh().catch(() => undefined);
    if (!allowed) return;
    const send = () => { if (navigator.onLine) void refresh().then(() => sendScans(email)).catch(() => undefined); };
    send();
    const timer = setInterval(send, 10_000);
    window.addEventListener('online', send);
    return () => { clearInterval(timer); window.removeEventListener('online', send); };
  }, [email, allowed]);
}
