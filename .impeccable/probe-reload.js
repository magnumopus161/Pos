(async () => {
  const reload = document.querySelector('#blazor-error-ui a.reload');
  if (!reload) return { reloadFound: false, text: document.body.innerText.slice(0, 120) };
  reload.click();
  await new Promise(r => setTimeout(r, 4000));
  return { reloadFound: true, url: location.href };
})()
