// Talks to both APIs. Mawid is on the same address as this page, and MedLog's address comes with the patient's pass.

export type Role = 'patient' | 'doctor';
type Tokens = { accessToken: string; accessTokenExpiresAtUtc: string; refreshToken: string };
export type Session = { clinicId: string; patient: Tokens; doctor: Tokens; expiresAtUtc: string };

export type Status = 'Held' | 'Confirmed' | 'CheckedIn' | 'Completed' | 'NoShow' | 'Cancelled' | 'Expired';
export type Appointment = {
  id: string; doctorNameEn: string; doctorNameAr: string; clinicNameEn: string; clinicNameAr: string;
  serviceNameEn: string; serviceNameAr: string; startsAtUtc: string; status: Status; sharesHealthRecord: boolean;
};
export type Visit = { appointment: Appointment; patientName: string };
export type Service = { id: string; nameEn: string; nameAr: string; durationMinutes: number };
export type Doctor = { id: string; nameEn: string; nameAr: string; services: Service[] };
export type Clinic = { nameEn: string; nameAr: string; doctors: Doctor[] };
export type Reading = { recordedAt: string; value1?: number | null; value2?: number | null; unit?: string | null };
export type Medicine = {
  name: string; dosage: string; instructions?: string | null; times?: string[]; endDate?: string | null; prescribedBy?: string | null;
};
export type HealthRecord = {
  name: string; heightCm?: number | null; weightKg?: number | null; hasDiabetes: boolean; hasHighBp: boolean;
  medications: Medicine[]; bloodPressure: Reading[]; bloodSugar: Reading[];
};
export type Prescription = {
  name: string; dosage: string; instructions: string | null; times: string[]; days: number | null; acceptWarnings: boolean;
};
export type Warning = { with: string; severity: string; summary?: string | null };
export type Dose = {
  doseId: string; plannedAtUtc: string; status: string; medication: { name: string; dosage?: string | null; instructions?: string | null };
};
export type Vital = Reading & { id: string; type: 'BloodPressure' | 'BloodSugar' };

export class ApiError extends Error {
  constructor(readonly status: number, message: string, readonly body: Record<string, unknown>) {
    super(message);
  }
}

/** The demo is over or was deleted, so the visitor has to start again. */
export class SessionEnded extends Error {}

const STORAGE_KEY = 'mawid-demo';

export function loadSession(): Session | null {
  try {
    const session = JSON.parse(localStorage.getItem(STORAGE_KEY) ?? 'null') as Session | null;
    return session && new Date(session.expiresAtUtc) > new Date() ? session : null;
  } catch {
    return null;
  }
}

export const clearSession = () => localStorage.removeItem(STORAGE_KEY);

async function send<T>(url: string, method: string, body?: unknown, token?: string): Promise<T> {
  const response = await fetch(url, {
    method,
    headers: {
      ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  let json: unknown = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    // An error page from a proxy, for example. The status says enough.
  }
  if (response.ok) return json as T;

  const problem = (json ?? {}) as Record<string, unknown>;
  const fields = problem.errors ? Object.values(problem.errors as Record<string, string[]>).flat() : [];
  const message = fields[0] ?? problem.detail ?? problem.message ?? problem.title ?? `Error ${response.status}`;
  throw new ApiError(response.status, String(message), problem);
}

// Asking also wakes MedLog, so the first check starts when the page opens and everyone shares it.
let awake: Promise<void> | null = null;

export function wakeUp(): Promise<void> {
  return (awake ??= (async () => {
    // About three minutes. After that the visitor sees the usual message with a way to try again.
    for (let attempt = 0; attempt < 45; attempt++) {
      try {
        if ((await send<{ ready: boolean }>('/api/v1/demo/status', 'GET')).ready) return;
      } catch (e) {
        if (e instanceof ApiError && e.status === 404) return;
      }
      await new Promise((resolve) => setTimeout(resolve, 4000));
    }
  })());
}

export async function startSession(): Promise<Session> {
  await wakeUp();
  const session = await send<Session>('/api/v1/demo/sessions', 'POST');
  localStorage.setItem(STORAGE_KEY, JSON.stringify(session));
  medlogPass = null;
  return session;
}

// A refresh token works once, so requests that need a new token at the same time share one refresh.
const refreshing: Partial<Record<Role, Promise<string>>> = {};

function refresh(role: Role): Promise<string> {
  return (refreshing[role] ??= (async () => {
    try {
      const session = loadSession();
      if (!session) throw new SessionEnded();
      const tokens = await send<Tokens>('/api/v1/auth/refresh', 'POST', { refreshToken: session[role].refreshToken });
      const latest = loadSession() ?? session;
      localStorage.setItem(STORAGE_KEY, JSON.stringify({ ...latest, [role]: tokens }));
      return tokens.accessToken;
    } catch (e) {
      if (e instanceof ApiError && e.status === 401) {
        clearSession();
        throw new SessionEnded();
      }
      throw e;
    } finally {
      delete refreshing[role];
    }
  })());
}

const soon = () => Date.now() + 30_000;

async function mawid<T>(role: Role, method: string, path: string, body?: unknown): Promise<T> {
  const session = loadSession();
  if (!session) throw new SessionEnded();
  const tokens = session[role];
  const token = new Date(tokens.accessTokenExpiresAtUtc).getTime() > soon() ? tokens.accessToken : await refresh(role);
  try {
    return await send<T>(`/api/v1${path}`, method, body, token);
  } catch (e) {
    if (!(e instanceof ApiError) || e.status !== 401) throw e;
    return await send<T>(`/api/v1${path}`, method, body, await refresh(role));
  }
}

type Pass = { accessToken: string; expiresAtUtc: string; apiUrl: string };
let medlogPass: Promise<Pass & { subjectId: string }> | null = null;

async function getPass() {
  const current = await medlogPass?.catch(() => null);
  if (current && new Date(current.expiresAtUtc).getTime() > soon()) return current;
  medlogPass = (async () => {
    const pass = await mawid<Pass>('patient', 'POST', '/me/medlog-token');
    const self = await send<{ id: string }>(`${pass.apiUrl}/api/v1/subjects/self`, 'GET', undefined, pass.accessToken);
    return { ...pass, subjectId: self.id };
  })();
  return medlogPass;
}

async function medlog<T>(method: string, path: string, body?: (subjectId: string) => unknown): Promise<T> {
  const pass = await getPass();
  return send<T>(`${pass.apiUrl}/api/v1${path}`, method, body?.(pass.subjectId), pass.accessToken);
}

export const api = {
  clinic: (id: string) => send<Clinic>(`/api/v1/clinics/${id}`, 'GET'),
  times: async (doctorId: string, serviceId: string, date: string) =>
    (await send<{ startTimesUtc: string[] }>(
      `/api/v1/doctors/${doctorId}/availability?serviceId=${serviceId}&date=${date}`, 'GET')).startTimesUtc,

  myVisits: async () => (await mawid<{ items: Appointment[] }>('patient', 'GET', '/appointments/mine?pageSize=50')).items,
  book: (doctorId: string, serviceId: string, startsAt: string) =>
    mawid<Appointment>('patient', 'POST', '/appointments', { doctorId, serviceId, startsAt }),
  cancel: (id: string) => mawid<Appointment>('patient', 'POST', `/appointments/${id}/cancel`),
  share: (id: string, shared: boolean) => mawid<Appointment>('patient', 'PUT', `/appointments/${id}/record-sharing`, { shared }),

  doctorDay: (date: string) => mawid<Visit[]>('doctor', 'GET', `/appointments/assigned?date=${date}`),
  setStatus: (id: string, status: Status) => mawid<Appointment>('doctor', 'POST', `/appointments/${id}/status`, { status }),
  record: (id: string) => mawid<HealthRecord>('doctor', 'GET', `/appointments/${id}/health-record`),
  prescribe: (id: string, prescription: Prescription) =>
    mawid<{ doses: number }>('doctor', 'POST', `/appointments/${id}/prescriptions`, prescription),

  medicines: async () =>
    (await medlog<{ current: Medicine[] }>('POST', '/subjects/medications/summary', (subjectId) => ({ subjectId }))).current,
  doses: async (date: string) =>
    (await medlog<{ reminders: Dose[] }>('POST', '/subjects/reminders', (subjectId) => ({ subjectId, date }))).reminders
      // Two medicines at the same time keep their places when one is ticked.
      .sort((a, b) => a.plannedAtUtc.localeCompare(b.plannedAtUtc) || a.medication.name.localeCompare(b.medication.name)),
  takeDose: (id: string) => medlog<void>('POST', '/schedules/doses/status', () => ({ id, status: 'taken' })),
  vitals: () => medlog<Vital[]>('GET', '/vitals'),
  addVital: (vital: { type: Vital['type']; value1: number; value2: number | null; unit: string }) =>
    medlog<Vital>('POST', '/vitals', () => ({ ...vital, recordedAt: new Date().toISOString() })),
};
