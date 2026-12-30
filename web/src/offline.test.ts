import { expect, test } from 'vitest';
import type { Bundle } from './api';
import { applyScan } from './offline';

const name = { en: 'x', bn: '' };
const step = (sequence: number, waiting: number) => ({ sequence, name, machine: '', waiting, good: 0, rejected: 0, by: [] });
const bundle: Bundle = { code: 'B1', orderNumber: '', style: name, colour: name, swatch: '', size: 'M', shade: 'A', roll: 'R', pieces: 20, lineId: 1, line: name, complete: false, next: 10, steps: [step(10, 20), step(20, 0)] };

test('good pieces move on and rejected ones do not', () => {
  const after = applyScan(bundle, { operatorCode: 'E1', sequence: 10, good: 18, rejected: 2 });
  expect(after.steps.map((s) => s.waiting)).toEqual([0, 18]);
  expect(after.next).toBe(20);
  expect(applyScan(after, { operatorCode: 'E1', sequence: 20, good: 18, rejected: 0 }).complete).toBe(true);
});

test('the device refuses what the server would refuse', () => {
  expect(() => applyScan(bundle, { operatorCode: 'E1', sequence: 20, good: 1, rejected: 0 })).toThrow('scan.tooMany');
  expect(() => applyScan(bundle, { operatorCode: 'E1', sequence: 10, good: 0, rejected: 0 })).toThrow('scan.quantity');
  expect(() => applyScan(bundle, { operatorCode: 'E1', sequence: 99, good: 1, rejected: 0 })).toThrow('scan.notOnRoute');
});
