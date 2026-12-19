import { ChangeDetectionStrategy, Component, OnInit, PLATFORM_ID, inject, input, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Problem, problem } from '../../core/api/api';
import { Button, Field } from '../../shared/ui/button';
import { Consent } from './consent';
import { MarketingApi } from './marketing.api';

/** Contact form (canvas MktAbout right column): saved to the DB and emailed to the owner. Honeypot, rate limited, no captcha. */
@Component({
  selector: 'app-contact-form',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, Button, Field],
  template: `
    <section class="box mk-form" aria-labelledby="contact-h">
      <h2 id="contact-h" style="margin:0">Contact us</h2>
      @if (sent()) {
        <div class="notice" role="status">Thanks, your message is on its way. We reply within 2 working days.</div>
      } @else {
        <form class="stack" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <label class="label">Name <input appField formControlName="name" autocomplete="name" required /></label>
          <label class="label">Email <input appField type="email" formControlName="email" autocomplete="email" required /></label>
          <label class="label">Message <textarea appField formControlName="message" rows="5" required></textarea></label>
          <label class="mk-hp" aria-hidden="true">Website <input formControlName="website" tabindex="-1" autocomplete="off" /></label>
          @if (error(); as e) {
            <div class="alert" role="alert">{{ e.title }}</div>
          }
          <button appButton="primary" type="submit" [disabled]="busy()">Send</button>
        </form>
        <div class="small mut">We reply within 2 working days.</div>
      }
    </section>
  `,
})
export class ContactForm {
  /** Public form API. */
  private readonly api = inject(MarketingApi);
  /** Conversion events. */
  private readonly consent = inject(Consent);
  /** Fields (website = honeypot). */
  protected readonly form = inject(FormBuilder).nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(100)]],
    email: ['', [Validators.required, Validators.email]],
    message: ['', [Validators.required, Validators.maxLength(4000)]],
    website: [''],
  });
  /** True while sending. */
  protected readonly busy = signal(false);
  /** True once sent. */
  protected readonly sent = signal(false);
  /** Error to show. */
  protected readonly error = signal<Problem | null>(null);

  /** Validates and sends the message. */
  protected async submit(): Promise<void> {
    const f = this.form.controls;
    const msg = f.name.invalid ? 'Enter your name.' : f.email.invalid ? 'Enter a valid email address.' : f.message.invalid ? 'Write a message (up to 4000 characters).' : null;
    if (msg) return this.error.set({ status: 0, title: msg });
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.api.contact(this.form.getRawValue());
      this.consent.event('contact_submit');
      this.sent.set(true);
    } catch (e) {
      this.error.set(problem(e));
    } finally {
      this.busy.set(false);
    }
  }
}

/** /contact. */
@Component({
  selector: 'app-contact-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ContactForm],
  template: `
    <section class="mk-hero">
      <h1>Contact</h1>
      <p class="mut">Questions about the beta, pricing or your data? Send us a message.</p>
    </section>
    <div style="max-width:560px"><app-contact-form /></div>
  `,
})
export class ContactPage {}

/** /about (canvas MktAbout): the story (owner writes the real one) and the contact form. */
@Component({
  selector: 'app-about-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ContactForm, RouterLink],
  template: `
    <div class="mk-split" style="align-items:start">
      <section class="mk-prose">
        <h1>About us</h1>
        <p>
          We are building a project management tool for one kind of team only: software teams. Most tools try to serve every department, and
          end up with a lot of settings and little about how software actually ships: sprints, code review, QA and bugs.
        </p>
        <p>The goal is simple: anyone on the team should know where every project stands in a few seconds, without a status meeting.</p>
        <p class="mut">[PLACEHOLDER: the owner’s own story, who builds it and why. Written by the owner.]</p>
        <p>We are in a private beta. <a routerLink="/join-beta">Join the waitlist</a> to try it.</p>
      </section>
      <app-contact-form />
    </div>
  `,
})
export class AboutPage {}

/** /join-beta: waitlist (email, team size, role), double opt-in. ?confirm=TOKEN confirms; ?plan= records interest. */
@Component({
  selector: 'app-join-beta',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, RouterLink, Button, Field],
  template: `
    <div class="mk-split" style="align-items:start">
      <section class="mk-hero" style="padding-top:0">
        <h1>Join the beta</h1>
        <p class="mut">The private beta is by invitation. Leave your email and we will send an invite as places open. Free during the beta.</p>
        <p class="small mut">
          Already have an invite code? <a routerLink="/app/sign-up" (click)="consent.event('signup_start')">Create your workspace</a>
        </p>
      </section>
      <section class="box mk-form" aria-label="Waitlist">
        @switch (state()) {
          @case ('confirmed') {
            <div class="notice" role="status">You are on the list. We will email you when your invite is ready.</div>
          }
          @case ('sent') {
            <div class="notice" role="status">Check your inbox: click the link in our email to confirm your address.</div>
          }
          @default {
            <form class="stack" [formGroup]="form" (ngSubmit)="submit()" novalidate>
              <label class="label">Work email <input appField type="email" formControlName="email" autocomplete="email" required /></label>
              <label class="label"
                >Team size
                <select appField formControlName="teamSize" required>
                  <option value="">Choose…</option>
                  @for (s of sizes; track s) {
                    <option [value]="s">{{ s }}</option>
                  }
                </select>
              </label>
              <label class="label"
                >Your role
                <select appField formControlName="role" required>
                  <option value="">Choose…</option>
                  @for (r of roles; track r) {
                    <option [value]="r">{{ r }}</option>
                  }
                </select>
              </label>
              <label class="mk-hp" aria-hidden="true">Website <input formControlName="website" tabindex="-1" autocomplete="off" /></label>
              <div class="small mut">We use your email only for the beta. See the <a routerLink="/legal/privacy">Privacy Policy</a>.</div>
              @if (error(); as e) {
                <div class="alert" role="alert">{{ e.title }}</div>
              }
              <button appButton="primary" type="submit" [disabled]="busy()">Join the waitlist</button>
            </form>
          }
        }
      </section>
    </div>
  `,
})
export class JoinBeta implements OnInit {
  /** Confirm token from the email link. */
  readonly confirm = input<string>();
  /** Plan the visitor came from ("Notify me"). */
  readonly plan = input<string>();
  /** Public form API. */
  private readonly api = inject(MarketingApi);
  /** True in the browser. */
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  /** Conversion events. */
  protected readonly consent = inject(Consent);
  /** Team size choices. */
  protected readonly sizes = ['1–5', '6–10', '11–25', '26–50', '51+'];
  /** Role choices. */
  protected readonly roles = ['Engineering manager', 'Developer', 'QA / Tester', 'Product or project manager', 'Founder', 'Other'];
  /** Fields (website = honeypot). */
  protected readonly form = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    teamSize: ['', Validators.required],
    role: ['', Validators.required],
    website: [''],
  });
  /** Form, sent or confirmed. */
  protected readonly state = signal<'form' | 'sent' | 'confirmed'>('form');
  /** True while sending. */
  protected readonly busy = signal(false);
  /** Error to show. */
  protected readonly error = signal<Problem | null>(null);

  /** Confirms the address when the page opens from the email link (browser only). */
  async ngOnInit(): Promise<void> {
    const token = this.confirm();
    if (!token || !this.browser) return;
    try {
      await this.api.confirmWaitlist(token);
      this.state.set('confirmed');
    } catch (e) {
      this.error.set(problem(e));
    }
  }

  /** Validates and joins the waitlist. */
  protected async submit(): Promise<void> {
    const f = this.form.controls;
    const msg = f.email.invalid ? 'Enter a valid email address.' : f.teamSize.invalid ? 'Choose your team size.' : f.role.invalid ? 'Choose your role.' : null;
    if (msg) return this.error.set({ status: 0, title: msg });
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.api.joinWaitlist({ ...this.form.getRawValue(), plan: this.plan() ?? '' });
      this.consent.event('join_beta_submit');
      this.state.set('sent');
    } catch (e) {
      this.error.set(problem(e));
    } finally {
      this.busy.set(false);
    }
  }
}
