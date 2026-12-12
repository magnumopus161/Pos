(async () => {
  const cash = document.getElementById('opening-cash');
  const results = {};
  if (cash) {
    cash.focus();
    cash.value = '500000';
    cash.dispatchEvent(new Event('input', { bubbles: true }));
    cash.dispatchEvent(new Event('change', { bubbles: true }));
    results.cash = cash.value;
  } else {
    results.cash = 'missing';
  }
  await new Promise(r => setTimeout(r, 400));
  const button = [...document.querySelectorAll('button')].find(b => (b.textContent || '').trim() === 'Bắt đầu ca');
  results.buttonFound = !!button;
  if (button) button.click();
  return results;
})()
