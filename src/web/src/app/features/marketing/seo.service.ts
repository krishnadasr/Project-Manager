import { DOCUMENT, Injectable, inject } from '@angular/core';
import { Meta, Title } from '@angular/platform-browser';
import { BRAND } from '../../core/brand';
import { LEGAL } from './legal.config';
import { INDEXABLE, PageInfo, SITE_URL, canonical } from './pages';
import { PRICING } from './pricing';
import { PRICING_FAQ } from './pricing-faq';
import { SEARCH_CONSOLE_TOKEN } from './services';

/** Sets title, description, canonical, robots, Open Graph, Twitter and JSON-LD for a page (works while prerendering). */
@Injectable({ providedIn: 'root' })
export class Seo {
  /** Document title. */
  private readonly title = inject(Title);
  /** Head meta tags. */
  private readonly meta = inject(Meta);
  /** The document (server or browser). */
  private readonly doc = inject(DOCUMENT);

  /**
   * Applies a marketing page's head tags.
   * @param page Its registry entry.
   */
  apply(page: PageInfo): void {
    const url = canonical(page.path);
    const image = `${SITE_URL}/og/${page.path.replace(/\//g, '-') || 'home'}.png`;
    this.title.setTitle(page.title);
    this.robots(INDEXABLE && page.sitemap);
    for (const [k, v] of [
      ['name="description"', page.description],
      ['property="og:type"', 'website'],
      ['property="og:site_name"', BRAND.name],
      ['property="og:title"', page.title],
      ['property="og:description"', page.description],
      ['property="og:url"', url],
      ['property="og:image"', image],
      ['name="twitter:card"', 'summary_large_image'],
      ['name="twitter:title"', page.title],
      ['name="twitter:description"', page.description],
      ['name="twitter:image"', image],
    ]) {
      const [attr, name] = k.split('=');
      this.meta.updateTag({ [attr]: name.replace(/"/g, ''), content: v });
    }
    if (SEARCH_CONSOLE_TOKEN) this.meta.updateTag({ name: 'google-site-verification', content: SEARCH_CONSOLE_TOKEN });
    this.link(url);
    this.jsonLd(page);
  }

  /** App pages: noindex, no canonical, no structured data. */
  app(): void {
    this.robots(false);
    this.link(null);
    this.doc.getElementById('ld')?.remove();
  }

  /**
   * Sets the robots meta tag.
   * @param index True to allow indexing.
   */
  private robots(index: boolean): void {
    this.meta.updateTag({ name: 'robots', content: index ? 'index,follow' : 'noindex,nofollow' });
  }

  /**
   * Sets or removes the canonical link.
   * @param href Canonical URL, or null to remove it.
   */
  private link(href: string | null): void {
    let el = this.doc.head.querySelector<HTMLLinkElement>('link[rel="canonical"]');
    if (!href) return el?.remove();
    if (!el) {
      el = this.doc.createElement('link');
      el.rel = 'canonical';
      this.doc.head.appendChild(el);
    }
    el.href = href;
  }

  /**
   * Organization + SoftwareApplication (offers from the pricing config) everywhere; FAQPage only where a FAQ shows.
   * @param page The page.
   */
  private jsonLd(page: PageInfo): void {
    const graph: object[] = [
      { '@type': 'Organization', name: BRAND.name, url: `${SITE_URL}/`, ...(LEGAL.reviewed ? { legalName: LEGAL.companyName } : {}) },
      {
        '@type': 'SoftwareApplication',
        name: BRAND.name,
        applicationCategory: 'BusinessApplication',
        operatingSystem: 'Web',
        url: `${SITE_URL}/`,
        offers: PRICING.plans.map((p) => ({ '@type': 'Offer', name: p.name, price: String(p.price), priceCurrency: PRICING.currency })),
      },
    ];
    if (page.faq) {
      graph.push({
        '@type': 'FAQPage',
        mainEntity: PRICING_FAQ.map((q) => ({ '@type': 'Question', name: q.q, acceptedAnswer: { '@type': 'Answer', text: q.a } })),
      });
    }
    let el = this.doc.getElementById('ld');
    if (!el) {
      el = this.doc.createElement('script');
      el.id = 'ld';
      el.setAttribute('type', 'application/ld+json');
      this.doc.head.appendChild(el);
    }
    el.textContent = JSON.stringify({ '@context': 'https://schema.org', '@graph': graph });
  }
}
