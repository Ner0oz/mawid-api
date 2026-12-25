import { useEffect, useRef, useState, type KeyboardEvent, type PointerEvent } from 'react';
import type { Reading } from './api';
import { useText } from './i18n';

type Series = { name: string; color: string; value: (r: Reading) => number | null | undefined };

const HEIGHT = 190;
const PAD = { top: 14, right: 46, bottom: 26, left: 38 };

/** Readings over time, one line per series. Every value is also in the table below it. */
export function Chart({ title, unit, readings, series }: { title: string; unit: string; readings: Reading[]; series: Series[] }) {
  const { t, shortDay, time } = useText();
  const box = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(0);
  const [active, setActive] = useState<number | null>(null);

  useEffect(() => {
    const observer = new ResizeObserver(([entry]) => setWidth(entry.contentRect.width));
    observer.observe(box.current!);
    return () => observer.disconnect();
  }, []);

  const points = [...readings].sort((a, b) => a.recordedAt.localeCompare(b.recordedAt));
  const values = points.flatMap((p) => series.map((s) => s.value(p))).filter((v): v is number => v != null);
  const last = points.at(-1);
  const latest = last && series.map((s) => s.value(last)).filter((v) => v != null).join(' / ');

  const low = Math.floor((Math.min(...values) - 5) / 20) * 20;
  const high = Math.ceil((Math.max(...values) + 5) / 20) * 20;
  const step = high - low > 100 ? 40 : 20;
  const ticks = Array.from({ length: Math.floor((high - low) / step) + 1 }, (_, i) => low + i * step);
  const first = points[0] ? Date.parse(points[0].recordedAt) : 0;
  const span = last ? Date.parse(last.recordedAt) - first : 0;
  const x = (r: Reading) => PAD.left + (span ? (Date.parse(r.recordedAt) - first) / span : 0.5) * (width - PAD.left - PAD.right);
  const y = (v: number) => PAD.top + (1 - (v - low) / (high - low)) * (HEIGHT - PAD.top - PAD.bottom);

  const hover = (e: PointerEvent<SVGSVGElement>) => {
    const at = e.clientX - e.currentTarget.getBoundingClientRect().left;
    setActive(points.reduce((best, p, i) => (Math.abs(x(p) - at) < Math.abs(x(points[best]) - at) ? i : best), 0));
  };
  const move = (e: KeyboardEvent) => {
    if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return;
    e.preventDefault();
    const next = (active ?? points.length) + (e.key === 'ArrowRight' ? 1 : -1);
    setActive(Math.max(0, Math.min(points.length - 1, next)));
  };
  const shown = active === null ? undefined : points[active];

  return (
    <figure className="chart">
      <figcaption>
        <h3>{title}</h3>
        {latest && <p><span className="quiet">{t('latest')}</span> <strong className="figure"><bdi>{latest}</bdi></strong> <span className="quiet"><bdi>{unit}</bdi></span></p>}
      </figcaption>
      {series.length > 1 && points.length > 0 && (
        <p className="legend">{series.map((s) => <span key={s.name}><i style={{ background: s.color }} />{s.name}</span>)}</p>
      )}
      <div ref={box} className="plot" dir="ltr">
        {points.length === 0 && <p className="quiet">{t('noReadings')}</p>}
        {points.length > 0 && width > 0 && (
          <svg width={width} height={HEIGHT} role="img" aria-label={`${title}. ${t('latest')}: ${latest} ${unit}`} tabIndex={0}
            onPointerMove={hover} onPointerLeave={() => setActive(null)} onKeyDown={move} onBlur={() => setActive(null)}>
            {ticks.map((v) => (
              <g key={v}>
                <line x1={PAD.left} x2={width - PAD.right} y1={y(v)} y2={y(v)} className="grid" />
                <text x={PAD.left - 8} y={y(v) + 4} textAnchor="end">{v}</text>
              </g>
            ))}
            <text x={x(points[0])} y={HEIGHT - 6} textAnchor={span ? 'start' : 'middle'}>{shortDay(points[0].recordedAt)}</text>
            {span > 0 && <text x={x(last!)} y={HEIGHT - 6} textAnchor="end">{shortDay(last!.recordedAt)}</text>}
            {shown && <line x1={x(shown)} x2={x(shown)} y1={PAD.top} y2={HEIGHT - PAD.bottom} className="cross" />}
            {series.map((s) => {
              const own = points.filter((p) => s.value(p) != null);
              const end = own.at(-1);
              const marked = [end, shown].filter((p) => p && s.value(p) != null) as Reading[];
              return (
                <g key={s.name}>
                  <polyline points={own.map((p) => `${x(p)},${y(s.value(p)!)}`).join(' ')} style={{ stroke: s.color }} />
                  {marked.map((p, i) => <circle key={i} cx={x(p)} cy={y(s.value(p)!)} r={5} style={{ fill: s.color }} />)}
                  {end && <text x={x(end) + 10} y={y(s.value(end)!) + 4} className="value">{s.value(end)}</text>}
                </g>
              );
            })}
          </svg>
        )}
        {shown && (
          <div className="tip" style={{ left: Math.min(Math.max(x(shown), 70), width - 70) }}>
            {series.map((s) => <div key={s.name}><i style={{ background: s.color }} /><strong>{s.value(shown) ?? '–'}</strong> {series.length > 1 ? s.name : unit}</div>)}
            <span className="quiet">{shortDay(shown.recordedAt)}, {time(shown.recordedAt)}</span>
          </div>
        )}
      </div>
      {points.length > 0 && (
        <details>
          <summary>{t('showTable')}</summary>
          <div className="scroll">
            <table>
              <thead><tr><th>{t('date')}</th>{series.map((s) => <th key={s.name}>{s.name}</th>)}</tr></thead>
              <tbody>{[...points].reverse().map((p, i) => (
                <tr key={i}><td>{shortDay(p.recordedAt)}, {time(p.recordedAt)}</td>{series.map((s) => <td key={s.name}>{s.value(p) ?? '–'}</td>)}</tr>
              ))}</tbody>
            </table>
          </div>
        </details>
      )}
    </figure>
  );
}

export function PressureAndSugar({ pressure, sugar }: { pressure: Reading[]; sugar: Reading[] }) {
  const { t } = useText();
  return (
    <div className="charts">
      <Chart title={t('bp')} unit="mmHg" readings={pressure} series={[
        { name: t('systolic'), color: 'var(--series-1)', value: (r) => r.value1 },
        { name: t('diastolic'), color: 'var(--series-2)', value: (r) => r.value2 },
      ]} />
      <Chart title={t('sugar')} unit="mg/dL" readings={sugar} series={[{ name: t('sugar'), color: 'var(--series-1)', value: (r) => r.value1 }]} />
    </div>
  );
}
