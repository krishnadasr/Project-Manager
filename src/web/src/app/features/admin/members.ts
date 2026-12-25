import { CdkMenuModule } from '@angular/cdk/menu';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { problem } from '../../core/api/api';
import { AuthService, OrgRole, ROLE_LABEL } from '../../core/auth/auth.service';
import { Avatar, Badge } from '../../shared/ui/avatar-badge';
import { Button, Field } from '../../shared/ui/button';
import { Icon } from '../../shared/ui/icon';
import { Toasts } from '../../shared/ui/toast';
import { AskData, AskDialog } from '../../shared/ui/ask-dialog';
import { Overlays } from '../../shared/ui/overlays';
import { AdminApi } from './admin.api';
import { DeactivateDialog } from './deactivate-dialog';

interface Member {
  userId: string;
  name: string;
  email: string;
  role: OrgRole;
  reportsToUserId: string | null;
  active: boolean;
}
interface PendingInvite {
  id: string;
  email: string;
  role: OrgRole;
  expired: boolean;
}

/** Canvas OrgUsers: "Users and roles" (FR-1.3, FR-1.4, FR-12.1). Owner and Org Admin manage; Members can look. */
@Component({
  selector: 'app-members',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkMenuModule, ReactiveFormsModule, Avatar, Badge, Button, Field, Icon],
  styles: `
    .person { display: flex; align-items: center; gap: 10px; min-width: 190px; }
    .invite { padding: 16px; margin-bottom: 16px; }
    .invite form { display: flex; flex-wrap: wrap; gap: 10px; align-items: end; }
    .invite .label { flex: 1 1 220px; }
    select.field { min-width: 140px; }
    .mail { overflow-wrap: anywhere; }
    .matrix { margin-top: 20px; padding: 16px; overflow-x: auto; }
    .matrix td:not(:first-child), .matrix th:not(:first-child) { text-align: center; }
  `,
  template: `
    <div class="page-head">
      <h1>Users and roles</h1>
      @if (canInvite()) {
        <button appButton="primary" type="button" (click)="inviteOpen.set(!inviteOpen())"><app-icon name="plus" [size]="16" />Invite people</button>
      }
    </div>

    @if (inviteOpen()) {
      <section class="box invite" aria-label="Invite people">
        <form [formGroup]="invite" (ngSubmit)="send()" novalidate>
          <label class="label">Email <input appField type="email" formControlName="email" placeholder="name@company.com" required /></label>
          <label class="label" style="flex:0 0 auto"
            >Org role
            <select appField formControlName="role">
              @for (r of inviteRoles(); track r) {
                <option [value]="r">{{ label[r] }}</option>
              }
            </select>
          </label>
          <button appButton="primary" type="submit" [disabled]="busy()">Send invite</button>
        </form>
        @if (inviteError()) {
          <div class="alert" role="alert" style="margin-top:10px">{{ inviteError() }}</div>
        }
        <div class="mut small" style="margin-top:8px">{{ seats() }} of 10 seats used on the Free plan.</div>
      </section>
    }

    <section class="box" style="overflow-x:auto">
      <table class="table">
        <thead>
          <tr><th>Person</th><th>Org role</th><th>Reports to</th><th>Status</th><th><span class="sr-only">Actions</span></th></tr>
        </thead>
        <tbody>
          @for (m of members(); track m.userId) {
            <tr>
              <td><span class="person"><app-avatar [name]="m.name" [size]="28" /><span>{{ m.name }}<br /><span class="mut small mail">{{ m.email }}</span></span></span></td>
              <td data-label="Org role">
                @if (canManage()) {
                  <select appField [attr.aria-label]="'Org role for ' + m.name" [value]="m.role" [disabled]="!inviteRoles().includes(m.role)" (change)="setRole(m, $any($event.target).value)">
                    @for (r of roles; track r) {
                      <option [value]="r" [selected]="r === m.role" [disabled]="!inviteRoles().includes(r)">{{ label[r] }}</option>
                    }
                  </select>
                } @else {
                  {{ label[m.role] }}
                }
              </td>
              <td data-label="Reports to">
                @if (canManage()) {
                  <select appField [attr.aria-label]="'Manager of ' + m.name" (change)="setManager(m, $any($event.target).value)">
                    <option value="" [selected]="!m.reportsToUserId">Nobody</option>
                    @for (o of members(); track o.userId) {
                      @if (o.userId !== m.userId && (o.active || o.userId === m.reportsToUserId)) {
                        <option [value]="o.userId" [selected]="o.userId === m.reportsToUserId">{{ o.name }}</option>
                      }
                    }
                  </select>
                } @else {
                  <span class="mut">{{ nameOf(m.reportsToUserId) }}</span>
                }
              </td>
              <td data-label="Status"><app-badge [tone]="m.active ? 'ok' : undefined">{{ m.active ? 'Active' : 'Deactivated' }}</app-badge></td>
              <td>
                @if (canManage() && m.userId !== auth.me()?.userId) {
                  <button appButton="icon" type="button" [cdkMenuTriggerFor]="more" [attr.aria-label]="'Actions for ' + m.name"><app-icon name="dots" [size]="16" /></button>
                  <ng-template #more>
                    <div cdkMenu class="menu">
                      @if (m.active) {
                        <button cdkMenuItem class="menu-item" type="button" (click)="resetTwoFactor(m)">Reset two-factor</button>
                        <button cdkMenuItem class="menu-item" type="button" (click)="deactivate(m)">Deactivate</button>
                      } @else {
                        <button cdkMenuItem class="menu-item" type="button" (click)="reactivate(m)">Reactivate</button>
                      }
                    </div>
                  </ng-template>
                }
              </td>
            </tr>
          }
          @for (i of invites(); track i.id) {
            <tr>
              <td><span class="person"><app-avatar [name]="i.email" [size]="28" /><span class="mut mail">{{ i.email }}</span></span></td>
              <td data-label="Org role">{{ label[i.role] }}</td>
              <td></td>
              <td data-label="Status">
                <span class="row-wrap">
                  <app-badge [tone]="i.expired ? 'late' : 'watch'">{{ i.expired ? 'Expired' : 'Invited' }}</app-badge>
                  <button appButton="flat" type="button" (click)="resend(i)">Resend</button>
                  <button appButton="flat" type="button" (click)="revoke(i)" [attr.aria-label]="'Cancel invite for ' + i.email">Cancel</button>
                </span>
              </td>
              <td></td>
            </tr>
          }
        </tbody>
      </table>
    </section>

    <section class="box matrix" aria-label="Permission matrix" tabindex="0">
      <h2>Permission matrix</h2>
      <div class="mut small" style="margin-bottom:10px">Read-only: what each project role can do.</div>
      <table class="table keep">
        <thead>
          <tr>
            <th>Permission</th>
            @for (r of projectRoles(); track r) {
              <th>{{ spaced(r) }}</th>
            }
          </tr>
        </thead>
        <tbody>
          @for (p of projectPerms(); track p) {
            <tr>
              <td>{{ p }}</td>
              @for (r of projectRoles(); track r) {
                <td [attr.data-label]="r">{{ matrix()?.project?.[r]?.includes(p) ? '✓' : '·' }}</td>
              }
            </tr>
          }
        </tbody>
      </table>
    </section>
  `,
})
export class Members implements OnInit {
  /** HTTP client for API calls. */
  private readonly http = inject(HttpClient);
  /** Signed-in user and auth calls. */
  protected readonly auth = inject(AuthService);
  /** Admin API client. */
  private readonly admin = inject(AdminApi);
  /** Opens dialogs. */
  private readonly overlays = inject(Overlays);
  /** Shows toast messages. */
  private readonly toasts = inject(Toasts);
  /** Org role labels, for the template. */
  protected readonly label = ROLE_LABEL;
  /** Project role options. */
  protected readonly roles: OrgRole[] = ['Owner', 'Admin', 'Member', 'Guest'];
  /** Org members, deactivated ones too for those who manage them. */
  protected readonly members = signal<Member[]>([]);
  /** Pending invites (empty if the user may not invite). */
  protected readonly invites = signal<PendingInvite[]>([]);
  /** Seats in use: active people and open invites. */
  protected readonly seats = computed(() => this.members().filter((m) => m.active).length + this.invites().length);
  /** Project permission table from the server, for the roles grid. */
  protected readonly matrix = signal<{ project: Record<string, string[]> } | null>(null);
  /** True while the invite form is shown. */
  protected readonly inviteOpen = signal(false);
  /** True while a request is running (disables buttons). */
  protected readonly busy = signal(false);
  /** Invite form error; null when none. */
  protected readonly inviteError = signal<string | null>(null);
  /** True when the user may invite people. */
  protected readonly canInvite = computed(() => this.auth.me() !== null && this.auth.can('org.members.invite'));
  /** True when the user may change roles and managers. */
  protected readonly canManage = computed(() => this.auth.me() !== null && this.auth.can('org.members.manage'));
  /** Roles the user may give or change (only an Owner can invite, make or change an Owner). */
  protected readonly inviteRoles = computed(() => this.roles.filter((r) => r !== 'Owner' || this.auth.me()?.orgRole === 'Owner'));
  /** Project role names (grid columns). */
  protected readonly projectRoles = computed(() => Object.keys(this.matrix()?.project ?? {}));
  /** Every project permission (grid rows). */
  protected readonly projectPerms = computed(() => [...new Set(Object.values(this.matrix()?.project ?? {}).flat())]);
  /** Invite form: email and role. */
  protected readonly invite = inject(FormBuilder).nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    role: ['Member' as OrgRole],
  });

  /** Loads the permission table, members and invites. */
  async ngOnInit(): Promise<void> {
    this.matrix.set(await firstValueFrom(this.http.get<{ project: Record<string, string[]> }>('/api/permissions')));
    await this.reload();
  }

  /**
   * "TeamLead" → "Team Lead".
   * @param role Role name.
   */
  protected spaced(role: string): string {
    return role.replace(/([a-z])([A-Z])/g, '$1 $2');
  }

  /**
   * A member's name, or "—".
   * @param userId The member's user id.
   */
  protected nameOf(userId: string | null): string {
    return this.members().find((m) => m.userId === userId)?.name ?? '—';
  }

  /** Sends an invite from the form. */
  protected async send(): Promise<void> {
    if (this.invite.invalid) {
      this.inviteError.set('Enter a valid email address.');
      return;
    }
    this.busy.set(true);
    this.inviteError.set(null);
    try {
      await firstValueFrom(this.http.post('/api/org/invites', this.invite.getRawValue()));
      this.toasts.show(`Invite sent to ${this.invite.getRawValue().email}.`);
      this.invite.reset({ email: '', role: 'Member' });
      await this.reload();
    } catch (e) {
      this.inviteError.set(problem(e).title);
    } finally {
      this.busy.set(false);
    }
  }

  /**
   * Changes a member's org role.
   * @param m The member.
   * @param role The new role.
   */
  protected setRole(m: Member, role: OrgRole): Promise<void> {
    return this.patch(m, { role }, `${m.name} is now ${ROLE_LABEL[role]}.`);
  }

  /**
   * Sets who a member reports to.
   * @param m The member.
   * @param managerId Manager's user id; empty clears it.
   */
  protected setManager(m: Member, managerId: string): Promise<void> {
    return this.patch(m, { reportsToUserId: managerId || null }, `Manager line updated for ${m.name}.`);
  }

  /**
   * Opens the hand-over and deactivate dialog.
   * @param m The member.
   */
  protected deactivate(m: Member): void {
    this.overlays.openDialog<boolean, object, DeactivateDialog>(DeactivateDialog, { userId: m.userId, name: m.name }, `Deactivate ${m.name}`).closed.subscribe((done) => {
      if (done) void this.run(async () => undefined, `${m.name} is deactivated.`);
    });
  }

  /**
   * Gives access back.
   * @param m The member.
   */
  protected reactivate(m: Member): Promise<void> {
    return this.run(() => this.admin.reactivate(m.userId), 'They can sign in again. Their old tickets stay with whoever took over.');
  }

  /**
   * Removes a lost second factor, after a question.
   * @param m The member.
   */
  protected resetTwoFactor(m: Member): void {
    const data: AskData = { title: `Reset two-factor for ${m.name}?`, body: 'Do this only when you are sure it is them who lost their phone. They sign in with just their password until they set it up again.', confirm: 'Reset', danger: true };
    this.overlays.openDialog<true, AskData, AskDialog>(AskDialog, data, data.title).closed.subscribe((ok) => {
      if (ok) void this.run(() => this.admin.resetTwoFactor(m.userId), `Two-factor is reset for ${m.name}.`);
    });
  }

  /**
   * Sends an invite again.
   * @param i The pending invite.
   */
  protected async resend(i: PendingInvite): Promise<void> {
    await this.run(() => firstValueFrom(this.http.post(`/api/org/invites/${i.id}/resend`, {})), `Invite sent again to ${i.email}.`);
  }

  /**
   * Cancels an invite.
   * @param i The pending invite.
   */
  protected async revoke(i: PendingInvite): Promise<void> {
    await this.run(() => firstValueFrom(this.http.delete(`/api/org/invites/${i.id}`)), `Invite for ${i.email} cancelled.`);
  }

  /**
   * Saves member changes.
   * @param m The member.
   * @param body Fields to change.
   * @param done Toast text on success.
   */
  private patch(m: Member, body: object, done: string): Promise<void> {
    return this.run(() => firstValueFrom(this.http.patch(`/api/org/members/${m.userId}`, body)), done);
  }

  /**
   * Runs a call, shows a toast and reloads.
   * @param call The API call.
   */
  private async run(call: () => Promise<unknown>, done: string): Promise<void> {
    try {
      await call();
      this.toasts.show(done);
    } catch (e) {
      this.toasts.show(problem(e).title);
    }
    await this.reload();
  }

  /** Reloads members, and invites when the user may invite. */
  private async reload(): Promise<void> {
    this.members.set(await firstValueFrom(this.http.get<Member[]>(this.canManage() ? '/api/org/members/all' : '/api/org/members')));
    this.invites.set(this.canInvite() ? await firstValueFrom(this.http.get<PendingInvite[]>('/api/org/invites')) : []);
  }
}
