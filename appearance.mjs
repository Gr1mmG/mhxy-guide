const themeKey = 'mhxy-guide.theme';
const skinKey = 'wallpaper';
const supportedImages = new Set(['image/png', 'image/jpeg', 'image/webp']);
const maxBytes = 12 * 1024 * 1024;
const maxPixels = 40_000_000;

let databasePromise;

function openAppearanceDatabase() {
  if (databasePromise) return databasePromise;
  databasePromise = new Promise((resolve, reject) => {
    const request = indexedDB.open('mhxy-guide-appearance', 1);
    request.onupgradeneeded = () => request.result.createObjectStore('settings');
    request.onsuccess = () => {
      const database = request.result;
      database.onversionchange = () => {
        database.close();
        databasePromise = undefined;
      };
      resolve(database);
    };
    request.onerror = () => reject(request.error);
  }).catch(error => {
    databasePromise = undefined;
    throw error;
  });
  return databasePromise;
}

async function skinTransaction(mode, access) {
  const database = await openAppearanceDatabase();
  return new Promise((resolve, reject) => {
    const transaction = database.transaction('settings', mode);
    const request = access(transaction.objectStore('settings'));
    transaction.oncomplete = () => resolve(request.result);
    transaction.onabort = () => reject(transaction.error ?? new Error('图片设置未保存。'));
  });
}

async function validateImage(file) {
  if (!supportedImages.has(file.type)) throw new Error('请选择 PNG、JPG 或 WebP 图片。');
  if (file.size > maxBytes) throw new Error('图片超过 12 MB，请换一张。');
  let image;
  try {
    image = await createImageBitmap(file);
  } catch {
    throw new Error('无法读取这张图片，请换一张。');
  }
  try {
    if (image.width * image.height > maxPixels) throw new Error('图片尺寸过大，请缩小后再试。');
  } finally {
    image.close();
  }
}

export function bindAppearance() {
  const menu = document.querySelector('#appearance');
  const summary = menu.querySelector('summary');
  const choices = menu.querySelectorAll('[name="guide-theme"]');
  const wallpaper = document.querySelector('#guide-wallpaper');
  const preview = document.querySelector('#skin-preview');
  const previewBox = preview.parentElement;
  const fileName = document.querySelector('#skin-name');
  const input = document.querySelector('#skin-file');
  const upload = document.querySelector('#upload-skin');
  const remove = document.querySelector('#remove-skin');
  const status = document.querySelector('#appearance-status');
  let imageUrl;

  function showStatus(message, error = false) {
    status.textContent = message;
    status.hidden = !message;
    status.classList.toggle('skin-status-error', error);
  }

  function applyTheme(theme) {
    document.body.dataset.theme = theme;
    for (const choice of choices) choice.checked = choice.value === theme;
    document.querySelector('meta[name="theme-color"]').content = theme === 'dark' ? '#1b222a' : '#f8f8f5';
  }

  function applySkin(skin) {
    const oldUrl = imageUrl;
    imageUrl = skin ? URL.createObjectURL(skin.blob) : undefined;
    if (imageUrl) {
      wallpaper.src = preview.src = imageUrl;
      fileName.textContent = skin.name;
      fileName.title = skin.name;
    } else {
      wallpaper.removeAttribute('src');
      preview.removeAttribute('src');
      fileName.textContent = '';
      fileName.removeAttribute('title');
    }
    wallpaper.hidden = previewBox.hidden = remove.hidden = !imageUrl;
    document.body.classList.toggle('has-guide-skin', Boolean(imageUrl));
    if (oldUrl) URL.revokeObjectURL(oldUrl);
  }

  let theme = 'light';
  try {
    if (localStorage.getItem(themeKey) === 'dark') theme = 'dark';
  } catch {
    // The default remains available if the browser blocks storage.
  }
  applyTheme(theme);
  menu.hidden = false;

  for (const choice of choices) {
    choice.addEventListener('change', () => {
      if (!choice.checked) return;
      applyTheme(choice.value);
      try {
        localStorage.setItem(themeKey, choice.value);
      } catch {
        showStatus('底色已切换，浏览器未能保存此设置。', true);
      }
    });
  }

  function setBusy(busy) {
    upload.disabled = remove.disabled = busy;
  }

  upload.addEventListener('click', () => input.click());
  input.addEventListener('change', async () => {
    const [file] = input.files;
    input.value = '';
    if (!file) return;
    setBusy(true);
    showStatus('正在读取图片…');
    try {
      await validateImage(file);
      const skin = { blob: file, name: file.name };
      await skinTransaction('readwrite', store => store.put(skin, skinKey));
      applySkin(skin);
      showStatus('已保存图片皮肤。');
    } catch (error) {
      showStatus(error instanceof DOMException ? '无法保存图片，请检查浏览器存储空间后重试。' : error.message, true);
    } finally {
      setBusy(false);
      if (menu.open) upload.focus();
    }
  });

  remove.addEventListener('click', async () => {
    setBusy(true);
    try {
      await skinTransaction('readwrite', store => store.delete(skinKey));
      applySkin(null);
      showStatus('已移除图片。');
    } catch {
      showStatus('无法移除图片，请重试。', true);
    } finally {
      setBusy(false);
      if (menu.open) upload.focus();
    }
  });

  menu.addEventListener('keydown', event => {
    if (event.key !== 'Escape' || !menu.open) return;
    menu.open = false;
    summary.focus();
    event.stopPropagation();
  });
  document.addEventListener('click', event => {
    if (!menu.contains(event.target)) menu.open = false;
  });

  setBusy(true);
  skinTransaction('readonly', store => store.get(skinKey))
    .then(skin => { if (skin?.blob instanceof Blob) applySkin(skin); })
    .catch(() => showStatus('无法读取本机保存的皮肤。', true))
    .finally(() => setBusy(false));
}
