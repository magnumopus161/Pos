(async () => {
  const trigger = document.getElementById('lan-rotate-identity-trigger');
  if (!trigger) return { triggerFound: false };
  trigger.click();
  await new Promise(r => setTimeout(r, 1200));
  const dialog = document.getElementById('lan-rotate-identity');
  const opened = !!dialog && (dialog.open || dialog.matches(':modal'));
  const confirm = dialog && [...dialog.querySelectorAll('button')]
    .find(b => (b.textContent || '').trim() === 'Tạo lại chứng chỉ');
  if (!confirm) {
    return {
      triggerFound: true,
      dialogOpened: opened,
      confirmFound: false,
      dialogButtons: dialog ? [...dialog.querySelectorAll('button')].map(b => (b.textContent || '').trim()) : [],
      dialogText: dialog ? (dialog.textContent || '').replace(/\s+/g, ' ').trim().slice(0, 300) : null
    };
  }
  const confirmText = (dialog.textContent || '').replace(/\s+/g, ' ').trim().slice(0, 300);
  confirm.click();
  await new Promise(r => setTimeout(r, 6000));
  return { triggerFound: true, dialogOpened: opened, confirmFound: true, confirmText, urlAfter: location.href };
})()
