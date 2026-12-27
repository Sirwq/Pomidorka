// Let Escape dismiss the picker before the settings panel.
document.querySelectorAll('#settings select').forEach(field => {
  field.addEventListener('keydown', event => {
    if (event.key === 'Escape' && field.matches(':open')) event.stopPropagation();
  });
});
