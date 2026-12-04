const api = process.env.API_BASE_URL ?? 'http://127.0.0.1:5055/api';
const testId = Date.now().toString(36).toUpperCase();

function assert(condition, message) {
  if (!condition) {
    throw new Error(message);
  }
}

async function request(path, method = 'GET', body, expectedStatus = 200) {
  const options = { method, headers: body === undefined ? {} : { 'content-type': 'application/json' } };
  if (body !== undefined) {
    options.body = JSON.stringify(body);
  }

  const response = await fetch(`${api}${path}`, options);
  const text = await response.text();
  const data = text ? JSON.parse(text) : null;
  assert(
    response.status === expectedStatus,
    `${method} ${path}: expected ${expectedStatus}, received ${response.status}${text ? `: ${text}` : ''}`,
  );
  return data;
}

async function createClaim(market, policyNumber) {
  return request('/claims', 'POST', {
    market,
    claimType: 'Property',
    policyNumber,
    claimantName: 'Prototype Smoke Test',
    email: 'smoke-test@example.test',
    incidentDate: '2026-11-30',
    description: 'Synthetic lifecycle smoke test.',
    estimatedLoss: 12500,
  }, 201);
}

async function run() {
  assert((await request('/health')).status === 'ok', 'Health endpoint did not return ok.');
  assert((await request('/markets')).length === 6, 'Expected exactly six markets.');
  await request('/claims', 'POST', { market: 'XX' }, 400);
  await request('/claims', 'POST', {
    market: 'AU',
    claimType: 'Property',
    policyNumber: `SMOKE-MISSING-DATE-${testId}`,
    claimantName: 'Prototype Smoke Test',
    email: 'smoke-test@example.test',
    description: 'Synthetic invalid request.',
    estimatedLoss: 100,
  }, 400);

  const approved = await createClaim('HK', `SMOKE-HK-${testId}`);
  assert(approved.status === 'Submitted', 'New claim must start as Submitted.');
  await request(`/claims/${approved.id}/decision`, 'POST', {
    decision: 'Approved',
    reason: 'Too early',
    reserve: 1000,
  }, 409);
  await request(`/claims/${approved.id}/decision`, 'POST', {
    decision: 'Approved',
    reason: 'Reserve exceeds estimate',
    reserve: 13000,
  }, 400);
  assert((await request(`/claims/${approved.id}/assign`, 'POST', { staffName: 'Jordan Lee' })).status === 'UnderReview',
    'Assignment must move the claim into review.');
  assert((await request(`/claims/${approved.id}/request-information`, 'POST', {
    message: 'Please provide repair photos.',
  })).status === 'InformationRequested', 'Information request must change claim status.');
  assert((await request(`/claims/${approved.id}/information`, 'POST', {
    message: 'Photos are attached.',
    documents: ['C:\\fakepath\\damage.jpg'],
  })).status === 'UnderReview', 'Claimant reply must return the claim to review.');
  assert((await request(`/claims/${approved.id}/decision`, 'POST', {
    decision: 'Approved',
    reason: 'Covered under the policy.',
    reserve: 5000,
  })).status === 'Approved', 'Decision must approve the claim.');

  const claimantView = await request(`/claims/track/${approved.reference}`);
  assert(claimantView.status === 'Approved', 'Claimant tracking must reflect the decision.');
  assert(claimantView.decisionReason === 'Covered under the policy.', 'Claimant tracking must show its decision reason.');
  assert(!('policyNumber' in claimantView) && !('email' in claimantView), 'Claimant tracking leaked staff-only claim fields.');
  const details = await request(`/claims/${approved.id}`);
  assert(details.documents.includes('damage.jpg'), 'Document metadata should retain only the filename.');
  assert((await request(`/claims/${approved.id}/settle`, 'POST', {})).status === 'Settled',
    'An approved claim must be settleable.');

  const rejected = await createClaim('AU', `SMOKE-AU-${testId}`);
  await request(`/claims/${rejected.id}/assign`, 'POST', { staffName: 'Priya Nair' });
  assert((await request(`/claims/${rejected.id}/decision`, 'POST', {
    decision: 'Rejected',
    reason: 'Outside the policy terms.',
    reserve: 0,
  })).status === 'Rejected', 'Decision must reject the claim.');
  await request(`/claims/${rejected.id}/settle`, 'POST', {}, 409);

  const events = await request('/events');
  const claimEvents = events.filter((event) => event.claimId === approved.id);
  assert(claimEvents.length >= 6, 'Expected lifecycle events to be persisted with claim changes.');
  const dashboard = await request('/dashboard');
  assert(Array.isArray(dashboard.exposureByMarket), 'Dashboard must return exposure grouped by market/currency.');

  console.log('PASS: health, six markets, validation, transition guards, assign, information request/reply,');
  console.log('      approval, rejection, claimant-safe tracking, settlement, event log, and market exposure.');
  console.log(`Created synthetic test claims ${approved.reference} and ${rejected.reference}.`);
}

run().catch((error) => {
  console.error(error);
  process.exitCode = 1;
});
