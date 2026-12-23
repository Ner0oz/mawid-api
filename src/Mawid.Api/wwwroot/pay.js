// Shows what the mobile app will do: start a payment, open Moyasar's form, then ask the API to verify the result.
const message = document.getElementById('message');
const startForm = document.getElementById('start');

async function post(path, token, body) {
  const response = await fetch(`/api/v1${path}`, {
    method: 'POST',
    headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
    body: body && JSON.stringify(body),
  });
  const result = await response.json().catch(() => ({}));
  if (!response.ok) {
    const errors = Object.values(result.errors ?? {}).flat().join(' ');
    throw new Error(errors || result.detail || result.title || `Error ${response.status}`);
  }
  return result;
}

startForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  const { token, appointment } = Object.fromEntries(new FormData(startForm));
  try {
    const payment = await post(`/appointments/${encodeURIComponent(appointment.trim())}/payments`, token);
    // The bank's 3-D Secure page navigates away, so keep what is needed for when it comes back.
    sessionStorage.setItem('payment', JSON.stringify({ token, id: payment.paymentId }));
    startForm.hidden = true;
    message.textContent = `Fee: ${(payment.amountHalalas / 100).toFixed(2)} ${payment.currency}`;
    Moyasar.init({
      element: '.mysr-form',
      amount: payment.amountHalalas,
      currency: payment.currency,
      description: payment.description,
      publishable_api_key: payment.publishableKey,
      callback_url: location.origin + location.pathname,
      supported_networks: ['mada', 'visa', 'mastercard'],
      methods: ['creditcard'],
      metadata: payment.metadata,
    });
  } catch (error) {
    message.textContent = error.message;
  }
});

async function verifyAfterRedirect() {
  const moyasarPaymentId = new URLSearchParams(location.search).get('id');
  const saved = JSON.parse(sessionStorage.getItem('payment') ?? 'null');
  if (!moyasarPaymentId || !saved) {
    return;
  }

  startForm.hidden = true;
  message.textContent = 'Checking the payment…';
  try {
    const appointment = await post(`/payments/${saved.id}/verify`, saved.token, { moyasarPaymentId });
    message.textContent = `Appointment: ${appointment.status}. Payment: ${appointment.paymentStatus}.`;
    sessionStorage.removeItem('payment');
  } catch (error) {
    message.textContent = error.message;
  }
}

verifyAfterRedirect();
