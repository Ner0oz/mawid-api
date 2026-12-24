import { useState, type FormEvent } from 'react';
import { api, loadSession, type Appointment, type Vital } from './api';
import { PressureAndSugar } from './Chart';
import { riyadhDate, useText } from './i18n';
import { Loaded, MedicineList, Problem, StatusTag, useAction, useLoad } from './ui';

type Tab = 'myVisits' | 'bookVisit' | 'myHealth';

export function Patient() {
  const { t } = useText();
  const [tab, setTab] = useState<Tab>('myVisits');
  const [booked, setBooked] = useState(false);
  return (
    <main className="page">
      <nav className="tabs" aria-label={t('patient')}>
        {(['myVisits', 'bookVisit', 'myHealth'] as const).map((name) => (
          <button key={name} aria-current={tab === name ? 'page' : undefined} onClick={() => { setTab(name); setBooked(false); }}>{t(name)}</button>
        ))}
      </nav>
      <h1>{t(tab)}</h1>
      {tab === 'myVisits' && <>
        {booked && <p className="notice good" role="status">{t('booked')}</p>}
        <Visits />
      </>}
      {tab === 'bookVisit' && <Book onBooked={() => { setBooked(true); setTab('myVisits'); }} />}
      {tab === 'myHealth' && <Health />}
    </main>
  );
}

function Visits() {
  const { t } = useText();
  const visits = useLoad(api.myVisits, 'visits');
  return (
    <Loaded from={visits}>
      {(list) => list.length === 0
        ? <p className="quiet">{t('noVisits')}</p>
        : <ul className="visits">{list.map((v) => <VisitCard key={v.id} visit={v} onChange={visits.reload} />)}</ul>}
    </Loaded>
  );
}

function VisitCard({ visit, onChange }: { visit: Appointment; onChange: () => Promise<void> }) {
  const { t, pick, comma, day, time } = useText();
  const { busy, error, run } = useAction();
  const [asking, setAsking] = useState(false);
  const open = visit.status === 'Confirmed' || visit.status === 'CheckedIn' || visit.status === 'Held';
  return (
    <li className={open ? 'visit' : 'visit past'}>
      <div className="when"><strong>{time(visit.startsAtUtc)}</strong><span>{day(visit.startsAtUtc)}</span></div>
      <div className="what">
        <h2>{pick(visit.doctorNameEn, visit.doctorNameAr)}</h2>
        <p className="quiet">{pick(visit.serviceNameEn, visit.serviceNameAr)}{comma}{pick(visit.clinicNameEn, visit.clinicNameAr)}</p>
        <StatusTag status={visit.status} />
        {open && (
          <label className="switch">
            <input type="checkbox" role="switch" checked={visit.sharesHealthRecord} disabled={busy}
              onChange={(e) => { const shared = e.target.checked; void run(async () => { await api.share(visit.id, shared); await onChange(); }); }} />
            <span><strong>{t('share')}</strong><span className="quiet block">{t(visit.sharesHealthRecord ? 'shareOn' : 'shareOff')}</span></span>
          </label>
        )}
        {visit.status === 'Confirmed' && new Date(visit.startsAtUtc) > new Date() && (asking
          ? <p className="ask">{t('cancelSure')}
              <button className="danger" disabled={busy} onClick={() => void run(async () => { await api.cancel(visit.id); await onChange(); })}>{t('cancelVisit')}</button>
              <button className="plain" onClick={() => setAsking(false)}>{t('keepVisit')}</button></p>
          : <button className="link" onClick={() => setAsking(true)}>{t('cancelVisit')}</button>)}
        <Problem>{error}</Problem>
      </div>
    </li>
  );
}

function Book({ onBooked }: { onBooked: () => void }) {
  const { t, pick, comma, day, time } = useText();
  const clinic = useLoad(() => api.clinic(loadSession()?.clinicId ?? ''), 'clinic');
  const doctor = clinic.data?.doctors[0];
  const [serviceId, setServiceId] = useState<string>();
  const [date, setDate] = useState(() => riyadhDate(1));
  const [start, setStart] = useState<string>();
  const chosen = serviceId ?? doctor?.services[0]?.id;
  const times = useLoad(async () => (doctor && chosen ? api.times(doctor.id, chosen, date) : undefined), `${doctor?.id}/${chosen}/${date}`);
  const { busy, error, run } = useAction();

  return (
    <Loaded from={clinic}>
      {(c) => (
        <div className="book">
          <p className="lead">{pick(doctor!.nameEn, doctor!.nameAr)}{comma}{pick(c.nameEn, c.nameAr)}</p>
          <fieldset>
            <legend>{t('service')}</legend>
            <div className="chips">{doctor!.services.map((s) => (
              <button key={s.id} aria-pressed={s.id === chosen} onClick={() => { setServiceId(s.id); setStart(undefined); }}>
                {pick(s.nameEn, s.nameAr)} <span>{s.durationMinutes} {t('minutes')}</span>
              </button>))}</div>
          </fieldset>
          <fieldset>
            <legend>{t('day')}</legend>
            <div className="chips days">{Array.from({ length: 10 }, (_, i) => riyadhDate(i)).map((d) => (
              <button key={d} aria-pressed={d === date} onClick={() => { setDate(d); setStart(undefined); }}>{day(d)}</button>))}</div>
          </fieldset>
          <fieldset>
            <legend>{t('time')}</legend>
            <Loaded from={times}>
              {(list) => list.length === 0
                ? <p className="quiet">{t('noTimes')}</p>
                : <div className="chips times">{list.map((s) => <button key={s} aria-pressed={s === start} onClick={() => setStart(s)}>{time(s)}</button>)}</div>}
            </Loaded>
          </fieldset>
          <Problem>{error}</Problem>
          <button className="main" disabled={!start || busy} onClick={() => void run(async () => {
            try {
              await api.book(doctor!.id, chosen!, start!);
              onBooked();
            } catch (e) {
              setStart(undefined);
              void times.reload();
              throw e;
            }
          })}>{t('book')}</button>
          {!start && <p className="quiet">{t('pickTime')}</p>}
        </div>
      )}
    </Loaded>
  );
}

function Health() {
  const { t, time } = useText();
  const health = useLoad(async () => {
    const [doses, medicines, vitals] = await Promise.all([api.doses(riyadhDate()), api.medicines(), api.vitals()]);
    return { doses, medicines, vitals };
  }, 'health');
  const { busy, error, run } = useAction();
  return (
    <Loaded from={health}>
      {({ doses, medicines, vitals }) => (
        <>
          <Problem>{error}</Problem>
          <div className="columns">
            <section>
              <h2>{t('todayDoses')}</h2>
              {doses.length === 0 ? <p className="quiet">{t('noDoses')}</p> : (
                <ul className="rows">{doses.map((d) => (
                  <li key={d.doseId}>
                    <div><span className="clock">{time(d.plannedAtUtc)}</span> <strong><bdi>{d.medication.name}</bdi></strong> <bdi>{d.medication.dosage}</bdi></div>
                    {d.status === 'taken'
                      ? <span className="tag Completed">{t('taken')}</span>
                      : <button className="plain" disabled={busy} aria-label={`${t('take')}: ${d.medication.name} ${time(d.plannedAtUtc)}`}
                          onClick={() => void run(async () => { await api.takeDose(d.doseId); await health.reload(); })}>{t('take')}</button>}
                  </li>))}</ul>)}
            </section>
            <section><h2>{t('medicines')}</h2><MedicineList medicines={medicines} /></section>
          </div>
          <PressureAndSugar pressure={vitals.filter((v) => v.type === 'BloodPressure')} sugar={vitals.filter((v) => v.type === 'BloodSugar')} />
          <AddReading onAdded={health.reload} />
        </>
      )}
    </Loaded>
  );
}

function AddReading({ onAdded }: { onAdded: () => Promise<void> }) {
  const { t } = useText();
  const [type, setType] = useState<Vital['type']>('BloodPressure');
  const [added, setAdded] = useState(false);
  const { busy, error, run } = useAction();
  const pressure = type === 'BloodPressure';

  const submit = (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    const form = e.currentTarget;
    const values = new FormData(form);
    setAdded(false);
    void run(async () => {
      await api.addVital({
        type, value1: Number(values.get('value1')), value2: pressure ? Number(values.get('value2')) : null, unit: pressure ? 'mmHg' : 'mg/dL',
      });
      form.reset();
      setAdded(true);
      await onAdded();
    });
  };

  return (
    <section>
      <h2>{t('addReading')}</h2>
      <div className="chips">
        {(['BloodPressure', 'BloodSugar'] as const).map((x) => <button key={x} aria-pressed={type === x} onClick={() => { setType(x); setAdded(false); }}>{t(x === 'BloodPressure' ? 'bp' : 'sugar')}</button>)}
      </div>
      <form key={type} className="inline" onSubmit={submit}>
        <label>{pressure ? t('systolic') : t('sugar')}<input name="value1" type="number" inputMode="numeric" required min={pressure ? 60 : 20} max={pressure ? 260 : 600} /></label>
        {pressure && <label>{t('diastolic')}<input name="value2" type="number" inputMode="numeric" required min={30} max={160} /></label>}
        <button className="main" disabled={busy}>{t('add')}</button>
      </form>
      {added && <p className="notice good" role="status">{t('readingAdded')}</p>}
      <Problem>{error}</Problem>
    </section>
  );
}
