import { createContext, useContext } from 'react';

export type Lang = 'en' | 'ar';

const text = {
  // Landing
  title: ['One clinic visit, seen from both sides', 'زيارة عيادة واحدة من الجانبين'],
  intro: [
    'Book a visit as the patient and choose to share your health record. Then switch to the doctor, open the record and prescribe.',
    'احجز زيارة كمريضة واختر مشاركة سجلك الصحي. ثم انتقل إلى الطبيبة وافتح السجل واكتب وصفة.'],
  tryPatient: ['Try as patient', 'جرّب كمريضة'],
  tryDoctor: ['Try as doctor', 'جرّب كطبيبة'],
  noSignup: ['No sign-up. You get a private demo that is deleted after 24 hours.', 'بدون تسجيل. تحصل على تجربة خاصة بك تُحذف بعد 24 ساعة.'],
  starting: ['Setting up your demo…', 'نجهّز تجربتك…'],
  waking: ['Waking up the servers. They sleep when nobody is visiting, so this can take a minute or two.', 'نوقظ الخوادم. تنام عند عدم وجود زوار، فقد يستغرق ذلك دقيقة أو دقيقتين.'],
  pillbox: ['A weekly pill box with one lid open', 'علبة أدوية أسبوعية أحد أغطيتها مفتوح'],
  systems: ['Two systems, one visit', 'نظامان وزيارة واحدة'],
  mawidIs: ['Handles the appointment: free times, booking, check-in, and who may see what.', 'يدير الموعد: الأوقات المتاحة والحجز وتسجيل الوصول ومن يحق له الاطلاع.'],
  medlogIs: ['Keeps the health record: medicines, daily doses, blood pressure and glucose.', 'يحفظ السجل الصحي: الأدوية والجرعات اليومية وضغط الدم والسكر.'],
  phoneApp: ['Try the phone app (in Arabic)', 'جرّب تطبيق الهاتف'],
  code: ['Code on GitHub', 'الشيفرة على GitHub'],
  worth: ['Worth trying', 'جرّب هذا'],
  worth1: ['Stop sharing as the patient, then open the visit as the doctor. The record is closed at once.', 'أوقف المشاركة كمريضة ثم افتح الزيارة كطبيبة. يُغلق السجل فوراً.'],
  worth2: ['Prescribe aspirin. The patient takes warfarin, so you are warned before anything is saved.', 'اكتب وصفة أسبرين. المريضة تتناول الوارفارين، فيظهر تحذير قبل الحفظ.'],
  worth3: ['Complete the visit. The doctor can no longer open the record.', 'أنهِ الزيارة. لا تستطيع الطبيبة فتح السجل بعدها.'],
  built: ['How it is built', 'كيف بُني'],
  builtText: [
    'Two ASP.NET Core 10 APIs, each with its own PostgreSQL database, and this React website. PostgreSQL itself refuses double bookings. Mawid checks the patient’s choice on every request, then calls MedLog with a pass that lasts one minute.',
    'واجهتان برمجيتان بـ ASP.NET Core 10، لكل منهما قاعدة PostgreSQL، وهذا الموقع بـ React. قاعدة البيانات نفسها تمنع الحجز المزدوج. يتحقق موعد من اختيار المريض في كل طلب ثم يتصل بـ MedLog بتصريح مدته دقيقة واحدة.'],
  credit: ['MedLog began as a university senior project built by a team. Mawid, the link between them and this website came later.', 'بدأ MedLog كمشروع تخرج جامعي بناه فريق. أما موعد والربط بينهما وهذا الموقع فجاءت لاحقاً.'],
  madeUp: ['The people and data are made up, and nothing here is medical advice.', 'الأشخاص والبيانات من نسج الخيال، ولا شيء هنا يُعد نصيحة طبية.'],
  ended: ['Your demo has ended. Start a new one below.', 'انتهت تجربتك. ابدأ واحدة جديدة.'],
  busy: ['Too many demos were started from your network. Wait a minute and try again.', 'بدأت تجارب كثيرة من شبكتك. انتظر دقيقة ثم حاول مجدداً.'],
  // Shell
  patient: ['Patient', 'المريضة'], doctor: ['Doctor', 'الطبيبة'], home: ['Home', 'الرئيسية'],
  viewAs: ['View as', 'العرض كـ'], language: ['العربية', 'English'], retry: ['Try again', 'حاول مجدداً'],
  loading: ['Loading…', 'جارٍ التحميل…'], offline: ['The server can’t be reached. Check your connection and try again.', 'تعذر الوصول إلى الخادم. تحقق من الاتصال وحاول مجدداً.'],
  wentWrong: ['Something went wrong. Try again.', 'حدث خطأ ما. حاول مجدداً.'],
  // Patient
  myVisits: ['My visits', 'زياراتي'], bookVisit: ['Book a visit', 'حجز زيارة'], myHealth: ['My health', 'صحتي'],
  noVisits: ['You have no visits yet.', 'لا توجد زيارات بعد.'],
  share: ['Share my health record for this visit', 'مشاركة سجلي الصحي في هذه الزيارة'],
  shareOn: ['The doctor can see your medicines and readings until the visit ends.', 'تستطيع الطبيبة رؤية أدويتك وقراءاتك حتى نهاية الزيارة.'],
  shareOff: ['The doctor can’t see your health record.', 'لا تستطيع الطبيبة رؤية سجلك الصحي.'],
  cancelVisit: ['Cancel visit', 'إلغاء الزيارة'], keepVisit: ['Keep it', 'إبقاء الزيارة'], cancelSure: ['Cancel this visit?', 'إلغاء هذه الزيارة؟'],
  service: ['Type of visit', 'نوع الزيارة'], day: ['Day', 'اليوم'], time: ['Time', 'الوقت'], minutes: ['min', 'دقيقة'],
  noTimes: ['No free times on this day. Try another one.', 'لا توجد أوقات متاحة في هذا اليوم. جرّب يوماً آخر.'],
  book: ['Book this time', 'احجز هذا الوقت'], pickTime: ['Choose a time to continue.', 'اختر وقتاً للمتابعة.'],
  booked: ['Your visit is booked. Decide below whether the doctor can see your health record.', 'تم حجز زيارتك. قرّر أدناه إن كانت الطبيبة تستطيع رؤية سجلك الصحي.'],
  todayDoses: ['Today’s doses', 'جرعات اليوم'], noDoses: ['No doses today.', 'لا جرعات اليوم.'], take: ['Mark as taken', 'تم أخذها'], taken: ['Taken', 'أُخذت'],
  medicines: ['Medicines', 'الأدوية'], noMedicines: ['No current medicines.', 'لا أدوية حالية.'],
  prescribedBy: ['Prescribed by', 'وصفتها'], until: ['Until', 'حتى'], ongoing: ['Ongoing', 'مستمر'],
  bp: ['Blood pressure', 'ضغط الدم'], sugar: ['Blood glucose', 'سكر الدم'], systolic: ['Systolic', 'الانقباضي'], diastolic: ['Diastolic', 'الانبساطي'],
  noReadings: ['No readings yet.', 'لا قراءات بعد.'], showTable: ['Show as a table', 'عرض كجدول'], date: ['Date', 'التاريخ'],
  addReading: ['Add a reading', 'إضافة قراءة'], add: ['Add', 'إضافة'], latest: ['Latest', 'الأحدث'], readingAdded: ['Reading added.', 'أُضيفت القراءة.'],
  // Doctor
  visits: ['Visits', 'الزيارات'], noVisitsDay: ['No visits on this day.', 'لا زيارات في هذا اليوم.'], chooseVisit: ['Choose a visit to open it.', 'اختر زيارة لفتحها.'],
  checkIn: ['Check in', 'تسجيل الوصول'], complete: ['Complete visit', 'إنهاء الزيارة'],
  notShared: ['The patient hasn’t shared their record', 'لم تشارك المريضة سجلها'],
  notSharedText: ['Only the patient can turn this on. Switch to the patient to try it.', 'المريضة وحدها تستطيع تفعيل المشاركة. انتقل إلى المريضة لتجربتها.'],
  recordsOff: ['Health records are off', 'السجلات الصحية غير مفعّلة'],
  recordsOffText: ['This server runs without MedLog. Booking and visits still work.', 'يعمل هذا الخادم من دون MedLog. الحجز والزيارات يعملان كالمعتاد.'],
  visitOver: ['This visit is over', 'انتهت هذه الزيارة'], visitOverText: ['Access to the health record ended with it.', 'وانتهى معها الاطلاع على السجل الصحي.'],
  record: ['Health record', 'السجل الصحي'], height: ['Height', 'الطول'], weight: ['Weight', 'الوزن'], conditions: ['Conditions', 'الحالات'],
  diabetes: ['Diabetes', 'السكري'], highBp: ['High blood pressure', 'ضغط مرتفع'], none: ['None', 'لا يوجد'],
  prescribe: ['Prescribe', 'كتابة وصفة'], prescribeWait: ['Check the patient in to prescribe a medicine.', 'سجّل وصول المريضة لكتابة وصفة.'],
  medicine: ['Medicine', 'الدواء'], dosage: ['Dosage', 'الجرعة'], times: ['Times', 'الأوقات'], days: ['Days', 'الأيام'], instructions: ['Instructions (optional)', 'التعليمات (اختياري)'],
  ongoingTick: ['Ongoing treatment', 'علاج مستمر'], checkSave: ['Check and prescribe', 'تحقق واكتب الوصفة'],
  warnTitle: ['Look at this before you prescribe', 'راجع هذا قبل الوصفة'], nothingSaved: ['Nothing has been saved.', 'لم يُحفظ شيء.'],
  severityHigh: ['High risk', 'خطر مرتفع'], severityModerate: ['Moderate risk', 'خطر متوسط'], severityLow: ['Low risk', 'خطر منخفض'],
  notChecked: ['No interaction data in this demo for', 'لا توجد بيانات تفاعل في هذه التجربة لـ'],
  anyway: ['Prescribe anyway', 'اكتب الوصفة رغم ذلك'], change: ['Change it', 'تعديل'],
  prescribed: ['Prescribed. The doses are now in the patient’s calendar.', 'تمت الوصفة. الجرعات الآن في تقويم المريضة.'],
  // Status
  Held: ['Held', 'محجوز مؤقتاً'], Confirmed: ['Confirmed', 'مؤكد'], CheckedIn: ['Checked in', 'وصلت'], Completed: ['Completed', 'منتهية'],
  NoShow: ['No-show', 'لم تحضر'], Cancelled: ['Cancelled', 'ملغاة'], Expired: ['Expired', 'منتهية الصلاحية'],
} satisfies Record<string, [string, string]>;

export type Key = keyof typeof text;

/** Arabic, unless the link says ?lang=en or the visitor chose English before. */
export function firstLanguage(): Lang {
  const asked = new URLSearchParams(location.search).get('lang') ?? localStorage.getItem('mawid-lang');
  return asked === 'en' ? 'en' : 'ar';
}

// The demo's own texts, which the servers send in English. Anything a visitor typed is shown as it is.
const samples: Record<string, string> = {
  'Sara Demo': 'سارة (مريضة تجريبية)',
  'Dr Huda Salem': 'د. هدى سالم',
  'With food': 'مع الطعام',
  'Same time every day': 'في الوقت نفسه كل يوم',
  'Taking these together raises the risk of serious bleeding.': 'تناولهما معاً يزيد خطر حدوث نزيف شديد.',
  'The antibiotic can make warfarin stronger, so bleeding is more likely.': 'قد يقوّي المضاد الحيوي مفعول الوارفارين، فيزيد احتمال النزيف.',
  'Regular paracetamol can make warfarin slightly stronger.': 'الاستخدام المنتظم للباراسيتامول قد يقوّي مفعول الوارفارين قليلاً.',
  'Ibuprofen can weaken the heart protection of low-dose aspirin.': 'قد يُضعف الإيبوبروفين حماية القلب التي توفرها جرعة الأسبرين المنخفضة.',
  'Ibuprofen can weaken the blood pressure medicine and strain the kidneys.': 'قد يُضعف الإيبوبروفين مفعول دواء الضغط ويجهد الكليتين.',
  'The antibiotic can raise simvastatin levels and cause muscle damage.': 'قد يرفع المضاد الحيوي مستوى السيمفاستاتين ويسبب ضرراً في العضلات.',
  'Both raise potassium, which can affect the heart.': 'كلاهما يرفع البوتاسيوم، وقد يؤثر ذلك في القلب.',
  'Taking these together can cause a dangerous drop in blood pressure.': 'تناولهما معاً قد يسبب انخفاضاً خطيراً في ضغط الدم.',
  'Calcium blocks the thyroid medicine. Take them at least four hours apart.': 'يمنع الكالسيوم امتصاص دواء الغدة الدرقية. افصل بينهما أربع ساعات على الأقل.',
};

// The servers' error messages for what a visitor can do here. They are always in English.
const problems: Record<string, string> = {
  'This time was just taken. Choose another one.': 'حُجز هذا الوقت للتو. اختر وقتاً آخر.',
  'You already have an appointment at this time.': 'لديك موعد آخر في هذا الوقت.',
  "The doctor doesn't offer this start time. Choose one from the availability list.": 'هذا الوقت غير متاح لدى الطبيبة. اختر وقتاً من القائمة.',
  'This appointment can no longer be cancelled.': 'لم يعد بالإمكان إلغاء هذا الموعد.',
  "The appointment can't be changed to CheckedIn now.": 'لا يمكن تسجيل الوصول لهذا الموعد الآن.',
  "The appointment can't be changed to Completed now.": 'لا يمكن إنهاء هذا الموعد الآن.',
  'Someone else changed this at the same time. Reload and try again.': 'تغيّرت هذه البيانات في الوقت نفسه. حدّث الصفحة وحاول مجدداً.',
  'This visit is over, so there is nothing to share.': 'انتهت هذه الزيارة، فلا يوجد ما يُشارك.',
  'The record is only open before and during the visit.': 'السجل متاح قبل الزيارة وأثناءها فقط.',
  "The patient hasn't shared their health record for this visit.": 'لم تشارك المريضة سجلها الصحي في هذه الزيارة.',
  'Check the patient in first. Medicines can only be prescribed during the visit.': 'سجّل وصول المريضة أولاً. لا تُكتب الوصفات إلا أثناء الزيارة.',
  "Health records can't be reached right now. Try again soon.": 'تعذر الوصول إلى السجلات الصحية الآن. حاول مجدداً بعد قليل.',
  "Health records can't be reached right now, so check the record before you try again.":
    'تعذر الوصول إلى السجلات الصحية الآن. راجع السجل قبل أن تحاول مجدداً.',
  'Too many people are trying the demo. Come back later.': 'عدد كبير من الزوار يجربون الموقع الآن. عد لاحقاً.',
};

const RIYADH = 'Asia/Riyadh';
// Western digits and the Gregorian calendar in both languages, so dates and readings are easy to compare.
const locale = (lang: Lang) => (lang === 'ar' ? 'ar-SA-u-ca-gregory-nu-latn' : 'en-GB');

export function createTranslator(lang: Lang) {
  const format = (value: string | Date, options: Intl.DateTimeFormatOptions) =>
    new Intl.DateTimeFormat(locale(lang), { timeZone: RIYADH, ...options }).format(new Date(value));
  return {
    lang,
    t: (key: Key) => text[key][lang === 'ar' ? 1 : 0],
    pick: (en: string, ar: string) => (lang === 'ar' ? ar : en),
    sample: (value: string) => (lang === 'ar' ? samples[value] ?? value : value),
    /** An Arabic visitor never sees an English error, even one that isn't in the list. */
    problem: (message: string) => (lang === 'ar' ? problems[message] ?? text.wentWrong[1] : message),
    comma: lang === 'ar' ? '، ' : ', ',
    time: (value: string) => format(value, { hour: '2-digit', minute: '2-digit', hour12: false }),
    day: (value: string | Date) => format(value, { weekday: 'short', day: 'numeric', month: 'short' }),
    shortDay: (value: string | Date) => format(value, { day: 'numeric', month: 'short' }),
  };
}

export type Translator = ReturnType<typeof createTranslator>;
export const LanguageContext = createContext<Translator>(createTranslator('ar'));
export const useText = () => useContext(LanguageContext);

/** The date in Riyadh as yyyy-mm-dd, some days from now. */
export const riyadhDate = (daysAhead = 0) => new Date(Date.now() + (daysAhead * 24 + 3) * 3_600_000).toISOString().slice(0, 10);
