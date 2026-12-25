import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { BRAND } from '../../core/brand';
import { ThemeService } from '../../core/theme/theme.service';
import { Button } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';

/** Centered glass card used by every sign-in / sign-up screen (canvas: SignIn, SignUp, VerifyEmail, ResetPassword, AcceptInvite). */
@Component({
  selector: 'app-auth-card',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Button, Icon],
  styles: `
    :host { display: grid; place-items: center; min-height: 100dvh; padding: 24px 16px; }
    .box { width: 100%; max-width: var(--w, 420px); display: flex; flex-direction: column; gap: 14px; padding: 28px; }
    .brand { display: flex; align-items: center; gap: 10px; font-size: 16px; }
    .logo { width: 28px; height: 28px; border-radius: 8px; background: linear-gradient(135deg, var(--pri), var(--sand)); }
    .theme { position: fixed; top: 16px; right: 16px; }
    @media (max-width: 520px) { :host { padding-top: 66px; } .box { padding: 22px 18px; } } /* clear of the theme button */
  `,
  template: `
    <div class="blob" aria-hidden="true" style="width:620px;height:620px;background:var(--blob1);left:-160px;top:-220px;opacity:calc(.75*var(--bop))"></div>
    <div class="blob" aria-hidden="true" style="width:560px;height:560px;background:var(--blob2);right:-140px;bottom:-120px;opacity:calc(.6*var(--bop))"></div>
    <button
      appButton="icon"
      type="button"
      class="theme"
      [attr.aria-label]="theme.theme() === 'dark' ? 'Switch to light theme' : 'Switch to dark theme'"
      (click)="theme.toggle()"
    >
      <app-icon [name]="theme.theme() === 'dark' ? 'sun' : 'moon'" />
    </button>
    <main class="box">
      <div class="brand"><span class="logo" aria-hidden="true"></span><b>{{ brand.name }}</b></div>
      <ng-content />
    </main>
  `,
})
export class AuthCard {
  /** Product name, for the template. */
  protected readonly brand = BRAND;
  /** Light/dark theme. */
  protected readonly theme = inject(ThemeService);
}
