import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { useCallback, useEffect, useRef, useState, useSyncExternalStore } from 'react';

export type Text = { en: string; bn: string };
export type Role = 'manager' | 'cutting' | 'supervisor' | 'quality' | 'accounts';
export type Me = { email: string; name: Text; role: Role };
export type Step = { sequence: number; name: Text; machine: string; waiting: number; done: number; slowest: boolean };
export type Hour = { from: string; made: number; target: number; current: boolean };
export type Line = {
  id: number; name: Text; orderNumber: string; buyer: string; style: Text; operators: number; present: number; smv: number; made: number; targetNow: number; targetDay: number;
  efficiency: number; efficiencyRunning: number; targetEfficiency: number; stoppedMinutes: number; stopped: { reason: string; from: string } | null; hours: Hour[]; steps: Step[];
};
export type Floor = { now: string; shiftOver: boolean; lines: Line[] };
export type LineDetail = { line: Line; balancedPerHour: number | null; people: { id: number; code: string; name: Text; present: boolean; pieces: number }[]; stoppages: { reason: string; from: string; to: string | null; minutes: number }[] };
export type Bundle = {
  code: string; orderNumber: string; style: Text; colour: Text; swatch: string; size: string; shade: string; roll: string; pieces: number; line: Text | null; complete: boolean; next: number | null;
  steps: { sequence: number; name: Text; machine: string; waiting: number; good: number; rejected: number; by: Text[] }[];
};
export type Risk = 'onTime' | 'tight' | 'late' | 'stalled';
export type Order = { id: number; number: string; buyer: string; style: Text; shipOn: string; pieces: number; cut: number; sewn: number; finished: number; packed: number; rejected: number; inRework: number; readyOn: string | null; risk: Risk | null };
export type SizeQuantity = { size: string; pieces: number };
export type Colour = { colour: Text; swatch: string; sizes: SizeQuantity[]; pieces?: number };
export type Lay = { id: number; colour: Text; swatch: string; number: number; plies: number; pieces: number; marker: SizeQuantity[]; cutAt: string | null; bundles: number };
export type OrderDetail = { order: Order; colours: Colour[]; lays: Lay[]; canFinish: number; canPack: number };
export type Ticket = { code: string; orderNumber: string; style: Text; colour: Text; size: string; shade: string; roll: string; pieces: number; lay: number };
export type Defect = { id: number; bundleCode: string; line: Text; operation: Text; operator: Text; type: string; pieces: number; at: string };
export type Inspection = { id: number; orderNumber: string; lot: number; sample: number; critical: number; major: number; majorAccept: number; minor: number; minorAccept: number; passed: boolean; inspector: string; at: string };
export type Quality = { days: number; sewn: number; defects: number; perHundred: number; byType: { key: string; pieces: number }[]; byOperator: { name: Text; code: string; line: Text; defects: number; sewn: number; perHundred: number }[]; open: Defect[]; inspections: Inspection[] };
export type Style = { id: number; code: string; name: Text; smv: number };
export type Balance = { operators: number; smv: number; piecesPerHour: number; efficiency: number; stations: { operations: Text[]; machine: string; smv: number; operators: number; piecesPerHour: number; bottleneck: boolean }[] };
export type PayRow = { operatorId: number; code: string; name: Text; line: Text; days: number; pieces: number; earned: number; guaranteed: number; topUp: number; total: number; work: { operation: Text; style: string; pieces: number; paisaPerDozen: number }[] };
export type Pay = { year: number; month: number; workdays: number; total: number; topUp: number; rows: PayRow[] };

export type Waiting = { stoppedLines: number; coloursToPlan: number; laysToCut: number; piecesToFinish: number; piecesToPack: number; piecesToRepair: number; piecesToInspect: number };
export type Overview = { now: string; made: number; targetNow: number; targetDay: number; efficiency: number; present: number; people: number; faultsPerHundred: number; faults: number; waiting: Waiting; days: { day: string; made: number; today: boolean; lines: { line: Text; made: number }[] }[] };
export type Hit = { kind: 'order' | 'operator' | 'bundle'; path: string; title: Text; detail: Text };

/** The server sends a code and values. The page turns them into a sentence in the reader's language. */
export class ApiError extends Error {
  constructor(readonly code: string, readonly values: string[] = []) { super(code); }
}

export async function call<T>(method: string, path: string, body?: unknown): Promise<T> {
  let reply: Response;
  try {
    reply = await fetch(`/api${path}`, { method, headers: body === undefined ? undefined : { 'content-type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body) });
  } catch { throw new ApiError('network'); }
  if (reply.ok) return (reply.status === 204 ? null : await reply.json()) as T;
  if (reply.status === 401) window.dispatchEvent(new Event('signed-out'));
  if (reply.status === 403) throw new ApiError('forbidden');
  if (reply.status === 429) throw new ApiError('tooManyTries');
  const problem = await reply.json().catch(() => null) as { code?: string; values?: string[] } | null;
  throw new ApiError(problem?.code ?? 'unknown', problem?.values);
}

type Topic = 'line' | 'orders' | 'quality';
const listeners = new Set<(topic: Topic, id?: number) => void>();
const watchers = new Set<() => void>();
let online = false;
const setOnline = (value: boolean) => { online = value; watchers.forEach((w) => w()); };
const tell = (topic: Topic, id?: number) => listeners.forEach((l) => l(topic, id));

/** One connection for the whole app. After a break everything on screen is asked for again. */
export function connect(): () => void {
  const hub = new HubConnectionBuilder().withUrl('/hub').withAutomaticReconnect({ nextRetryDelayInMilliseconds: () => 3000 }).configureLogging(LogLevel.None).build();
  hub.on('line', (id: number) => tell('line', id));
  hub.on('orders', () => tell('orders'));
  hub.on('quality', () => tell('quality'));
  hub.onreconnecting(() => setOnline(false));
  hub.onreconnected(() => { setOnline(true); tell('line'); tell('orders'); tell('quality'); });
  let over = false;
  const start = () => { hub.start().then(() => setOnline(true)).catch(() => { if (!over) setTimeout(start, 3000); }); };
  start();
  return () => { over = true; setOnline(false); void hub.stop(); };
}
export const useOnline = () => useSyncExternalStore((w) => { watchers.add(w); return () => watchers.delete(w); }, () => online);

/** Loads a page's data and loads it again when the server says one of these topics changed. */
export function useApi<T>(path: string | null, topics: Topic[] = [], lineId?: number) {
  const [state, setState] = useState<{ path: string | null; data?: T; error?: ApiError }>({ path });
  const latest = useRef(0);
  const load = useCallback(async () => {
    if (!path) return;
    const mine = ++latest.current;
    try {
      const data = await call<T>('GET', path);
      if (mine === latest.current) setState({ path, data });
    } catch (e) {
      // Keep the last good figures on screen through a short break.
      if (mine === latest.current) setState((s) => (s.path === path && s.data ? s : { path, error: e as ApiError }));
    }
  }, [path]);
  const wanted = topics.join();
  useEffect(() => {
    void load();
    let timer: ReturnType<typeof setTimeout> | undefined;
    const onNews = (topic: Topic, id?: number) => {
      if (!wanted.split(',').includes(topic) || (lineId !== undefined && id !== undefined && id !== lineId)) return;
      timer ??= setTimeout(() => { timer = undefined; void load(); }, 150);
    };
    listeners.add(onNews);
    return () => { listeners.delete(onNews); clearTimeout(timer); latest.current++; };
  }, [load, wanted, lineId]);
  const current = state.path === path ? state : { path };
  return { data: current.data, error: current.error, reload: load, set: (data: T) => { latest.current++; setState({ path, data }); } };
}
