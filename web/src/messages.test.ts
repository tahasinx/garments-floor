import { readdirSync, readFileSync } from 'node:fs';
import { expect, test } from 'vitest';
import { messages, translate } from './messages';

const holes = (s: string) => [...s.matchAll(/\{(\w+)\}/g)].map((m) => m[1]).sort();

test('both languages fill in the same values', () => {
  for (const [key, [en, bn]] of Object.entries(messages)) expect(holes(bn), key).toEqual(holes(en));
});

test('Bangla sentences are written in Bangla', () => {
  for (const [key, [, bn]] of Object.entries(messages)) if (key !== 'common.language') expect(bn, key).toMatch(/[\u0980-\u09ff]/);
});

test('every rule the server can break has a sentence', () => {
  const read = (dir: string): string => readdirSync(dir, { withFileTypes: true }).map((f) => {
    const path = `${dir}/${f.name}`;
    return f.isDirectory() ? (/^(bin|obj|wwwroot)$/.test(f.name) ? '' : read(path)) : path.endsWith('.cs') ? readFileSync(path, 'utf8') : '';
  }).join('\n');
  const codes = [...read('../src').matchAll(/"((?:scan|stop|attendance|order|cut|bundle|stage|defect|inspection|login)\.\w+)"/g)].map((m) => `error.${m[1]}`);
  expect(codes.length).toBeGreaterThan(25);
  for (const code of codes) expect(messages, code).toHaveProperty([code]);
});

test('values are put in place', () => {
  expect(translate('en', 'error.bundle.plies', { 0: 80, 1: 79 })).toBe('The lay has 80 plies, but the rolls add up to 79.');
});
