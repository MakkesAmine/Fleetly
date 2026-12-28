import { DOCUMENT } from '@angular/common';
import { DestroyRef, effect, inject } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { Router } from '@angular/router';
import { I18n } from './i18n';

/** A page of an account or of an office: its title follows its language, and search engines leave it out. */
export function pageTitle(words: () => string): void {
  const [title, meta] = [inject(Title), inject(Meta)];
  effect(() => title.setTitle(`${words()} | Fleetly`));
  meta.updateTag({ name: 'robots', content: 'noindex' });
}

export interface PublicPage {
  title: string;
  description: string;
  /** Address of a picture on this site, for the previews of shared links. */
  image?: string;
  /** What the page is about, in the words of schema.org. */
  data?: object;
}

/** A page for everyone: search engines and shared links get its title, its summary, its two languages. */
export function publicPage(describe: () => PublicPage | undefined): void {
  const [title, meta, page] = [inject(Title), inject(Meta), inject(DOCUMENT)];
  const [i18n, router] = [inject(I18n), inject(Router)];
  const link = (rel: string, href: string, lang?: string) => {
    const element = page.createElement('link');
    Object.assign(element, { rel, href });
    if (lang) element.hreflang = lang;
    return element;
  };
  // The web server may already have written some of them for the first page
  const added: Element[] = [
    ...page.head.querySelectorAll('link[rel=canonical], link[rel=alternate]'),
  ];
  const clear = () => added.splice(0).forEach((element) => element.remove());

  effect(() => {
    const about = describe();
    if (!about) return;
    const address = page.location.origin + router.url.split(/[?#]/)[0];
    title.setTitle(about.title);
    meta.updateTag({ name: 'robots', content: 'index, follow' });
    meta.updateTag({ name: 'description', content: about.description });
    for (const [property, content] of Object.entries({
      'og:type': 'website',
      'og:site_name': 'Fleetly',
      'og:title': about.title,
      'og:description': about.description,
      'og:url': address,
      'og:locale': i18n.t('fr_TN', 'en_GB'),
      'og:image': page.location.origin + (about.image ?? '/cars/volkswagen-t-roc.webp'),
    }))
      meta.updateTag({ property, content });

    clear();
    added.push(
      link('canonical', address),
      link('alternate', `${address}?lang=fr`, 'fr'),
      link('alternate', `${address}?lang=en`, 'en'),
      link('alternate', address, 'x-default'),
    );
    if (about.data) {
      const data = page.createElement('script');
      data.type = 'application/ld+json';
      data.textContent = JSON.stringify({ '@context': 'https://schema.org', ...about.data });
      added.push(data);
    }
    page.head.append(...added);
  });
  inject(DestroyRef).onDestroy(clear);
}
