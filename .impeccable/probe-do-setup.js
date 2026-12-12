(async () => {
  const set = (id, value) => {
    const el = document.getElementById(id);
    if (!el) return 'missing:' + id;
    el.focus();
    el.value = value;
    el.dispatchEvent(new Event('input', { bubbles: true }));
    el.dispatchEvent(new Event('change', { bubbles: true }));
    return el.value === value ? 'ok' : 'mismatch:' + el.value;
  };
  const results = {
    display: set('display-name', 'Chủ quán'),
    username: set('username', 'owner'),
    password: set('password', 'Oracle-Onion-97'),
    confirm: set('confirm-password', 'Oracle-Onion-97')
  };
  await new Promise(r => setTimeout(r, 400));
  const button = [...document.querySelectorAll('button')].find(b => (b.textContent || '').includes('Tạo tài khoản'));
  results.buttonFound = !!button;
  if (button) button.click();
  return results;
})()
