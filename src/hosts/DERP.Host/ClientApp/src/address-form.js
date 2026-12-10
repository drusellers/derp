import Alpine from 'alpinejs';
import htmx from 'htmx.org';

if (!window.Alpine) {
    window.Alpine = Alpine;
    window.htmx = htmx;
    Alpine.start();
}
