import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AppNotification, NotificationPrefs, describeNotification } from '../../core/notifications/notifications.service';
import { NotificationPrefsCard, enabledKeys } from './notification-prefs';

const prefs = (): NotificationPrefs => ({
  kinds: [
    { kind: 'Assigned', label: 'Assigned to me', channels: ['InApp', 'Email', 'Digest'], on: ['InApp', 'Email'] },
    { kind: 'Standup', label: "My team's standup updates", channels: ['Digest'], on: ['Digest'] },
  ],
  timeZone: 'Asia/Kolkata',
  workingDays: [1, 2, 3, 4, 5],
  standupAt: '17:30:00',
});

describe('Notifications', () => {
  it('saves the event × channel grid (main)', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(NotificationPrefsCard);
    fixture.detectChanges();
    http.expectOne('/api/me/notifications').flush(prefs());
    await new Promise((r) => setTimeout(r));
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    (el.querySelector('input[aria-label="Assigned to me: Email now"]') as HTMLInputElement).click();
    fixture.detectChanges();
    (el.querySelector('button[appButton="primary"]') as HTMLButtonElement).click();
    const req = http.expectOne((r) => r.method === 'PUT' && r.url === '/api/me/notifications');
    expect(req.request.body).toEqual({ enabled: ['Assigned.InApp', 'Standup.Digest'], workingDays: [1, 2, 3, 4, 5], standupAt: '17:30:00' });
    // A channel a kind does not offer has no checkbox.
    expect(el.querySelector('input[aria-label="My team\'s standup updates: In app"]')).toBeNull();
  });

  it('describes batched and reminder notifications without an actor (edge)', () => {
    const n = (extra: Partial<AppNotification>): AppNotification => ({ id: '1', kind: 'Updates', ticketKey: 'NT-1', ticketTitle: 'Login', actorName: 'Ann', text: null, createdAt: '', read: false, ...extra });
    expect(describeNotification(n({ count: 6 }))).toBe('6 updates on NT-1 Login');
    expect(describeNotification(n({ kind: 'Overdue' }))).toBe('NT-1 Login is overdue');
    expect(enabledKeys(prefs())).toEqual(['Assigned.InApp', 'Assigned.Email', 'Standup.Digest']);
  });
});
