document.addEventListener('DOMContentLoaded', () => {
    const shell = document.querySelector('.portal-shell');
    const toggle = document.getElementById('sidebarToggle');
    const backdrop = document.getElementById('sidebarBackdrop');

    if (shell && toggle) {
        toggle.addEventListener('click', () => {
            const mobile = window.matchMedia('(max-width: 991.98px)').matches;
            const className = mobile ? 'sidebar-open' : 'sidebar-collapsed';
            const expanded = shell.classList.toggle(className);
            toggle.setAttribute('aria-expanded', String(expanded));
        });

        backdrop?.addEventListener('click', () => {
            shell.classList.remove('sidebar-open');
            toggle.setAttribute('aria-expanded', 'false');
        });

        document.addEventListener('keydown', event => {
            if (event.key === 'Escape' && shell.classList.contains('sidebar-open')) {
                shell.classList.remove('sidebar-open');
                toggle.setAttribute('aria-expanded', 'false');
                toggle.focus();
            }
        });

        window.addEventListener('resize', () => {
            if (!window.matchMedia('(max-width: 991.98px)').matches) {
                shell.classList.remove('sidebar-open');
            }
        });
    }

    document.querySelectorAll('[data-toggle-password]').forEach(button => {
        button.addEventListener('click', () => {
            const input = document.querySelector(button.dataset.togglePassword);
            if (!(input instanceof HTMLInputElement)) return;

            const showing = input.type === 'text';
            input.type = showing ? 'password' : 'text';
            button.setAttribute('aria-pressed', String(!showing));
            button.setAttribute('aria-label', showing ? 'Show password' : 'Hide password');
            const icon = button.querySelector('i');
            if (icon) icon.className = showing ? 'bi bi-eye' : 'bi bi-eye-slash';
        });
    });

    document.querySelectorAll('form[data-loading-form]').forEach(form => {
        form.addEventListener('submit', event => {
            if (!form.checkValidity()) return;
            const button = form.querySelector('[data-loading-button]');
            if (!(button instanceof HTMLButtonElement)) return;
            button.disabled = true;
            button.querySelector('.button-label')?.classList.add('opacity-75');
            button.querySelector('.spinner-border')?.classList.remove('d-none');
        });
    });

    document.querySelectorAll('[data-confirm]').forEach(form => {
        form.addEventListener('submit', event => {
            const message = form.getAttribute('data-confirm');
            if (message && !window.confirm(message)) {
                event.preventDefault();
            }
        });
    });

    document.querySelectorAll('[data-image-preview-input]').forEach(input => {
        input.addEventListener('change', () => {
            if (!(input instanceof HTMLInputElement) || !input.files?.length) return;
            const preview = document.querySelector(input.dataset.imagePreviewInput);
            if (!(preview instanceof HTMLImageElement)) return;

            const file = input.files[0];
            if (!file.type.startsWith('image/')) return;
            preview.src = URL.createObjectURL(file);
            preview.classList.remove('d-none');
            preview.onload = () => URL.revokeObjectURL(preview.src);
        });
    });

    document.querySelectorAll('[data-preview-image]').forEach(image => {
        image.addEventListener('error', () => {
            image.classList.add('d-none');
            image.nextElementSibling?.classList.remove('d-none');
        }, { once: true });
    });
});
