(() => {
  function ensureStylesheet(href) {
    if (document.querySelector(`link[href="${href}"]`)) return;
    const link = document.createElement('link');
    link.rel = 'stylesheet';
    link.href = href;
    document.head.append(link);
  }

  async function loadMenu() {
    ensureStylesheet('menu.css');
    ensureStylesheet('responsive.css');
    ensureStylesheet('https://cdn.jsdelivr.net/npm/bootstrap-icons@1.11.3/font/bootstrap-icons.min.css');
    const page = location.pathname.split('/').pop().toLowerCase();
    let placeholder = document.querySelector('[data-app-menu]');
    if (!placeholder) {
      placeholder = document.createElement('div');
      const menuByPage = {
        'editcompany.html': 'company',
        'listcompany.html': 'company',
        'editcampaign.html': 'campaign',
        'listcampaign.html': 'campaign',
        'listcompany4campaign.html': 'campaign',
        'healthcarecontentgroups.html': 'healthcare-content',
        'servicecatalog.html': 'services',
        'reportexamvisits.html': 'report-exam-visits',
      };
      placeholder.dataset.appMenu = menuByPage[page] || 'home';
      const oldMenu = document.querySelector('nav[aria-label="Điều hướng chính"]');
      if (oldMenu) oldMenu.replaceWith(placeholder);
      else (document.querySelector('header') || document.body.firstChild).before(placeholder);
    }
    if (['listcompany.html', 'listcampaign.html', 'reportexamvisits.html'].includes(page)) {
      placeholder.dataset.menuFullWidth = 'true';
    }
    try {
      const response = await fetch('menu.html', { cache: 'no-cache' });
      if (!response.ok) throw new Error(`HTTP ${response.status}`);
      placeholder.innerHTML = await response.text();
      if (placeholder.dataset.menuFullWidth === 'true') {
        placeholder.querySelector('.container-fluid')?.classList.remove('shell');
      }
      const active = placeholder.dataset.appMenu;
      const activeLink = placeholder.querySelector(`[data-menu="${CSS.escape(active)}"]`);
      if (activeLink) {
        activeLink.classList.add('active');
        activeLink.setAttribute('aria-current', 'page');
        const menuGroup = activeLink.closest('[data-menu-group]');
        if (menuGroup) {
          menuGroup.classList.add('active');
          menuGroup.open = true;
        }
      }
      const menu = placeholder.querySelector('.app-menu');
      const toggle = placeholder.querySelector('.app-menu-toggle');
      if (menu && toggle) {
        toggle.addEventListener('click', () => {
          const isOpen = menu.classList.toggle('is-open');
          toggle.setAttribute('aria-expanded', String(isOpen));
          toggle.setAttribute('aria-label', isOpen ? 'Đóng menu điều hướng' : 'Mở menu điều hướng');
          toggle.querySelector('i')?.classList.toggle('bi-x-lg', isOpen);
          toggle.querySelector('i')?.classList.toggle('bi-list', !isOpen);
        });
        menu.querySelectorAll('a').forEach((link) => {
          link.addEventListener('click', () => {
            if (window.matchMedia('(max-width: 767.98px)').matches) {
              menu.classList.remove('is-open');
              toggle.setAttribute('aria-expanded', 'false');
              toggle.setAttribute('aria-label', 'Mở menu điều hướng');
              toggle.querySelector('i')?.classList.remove('bi-x-lg');
              toggle.querySelector('i')?.classList.add('bi-list');
            }
          });
        });
      }
      document.addEventListener('click', (event) => {
        placeholder.querySelectorAll('.app-menu-dropdown[open]').forEach((menuGroup) => {
          if (!menuGroup.contains(event.target)) menuGroup.open = false;
        });
      });
    } catch (error) {
      console.error('Không tải được menu dùng chung.', error);
    }
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', loadMenu);
  else loadMenu();
})();
