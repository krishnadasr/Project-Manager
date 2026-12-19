// Pricing config: the pricing page, the home CTA and the SoftwareApplication JSON-LD read only this.
// Limits mirror src/platform/Plans.cs (the server enforces those); keep the two in step.

export interface PlanInfo {
  id: 'free' | 'pro' | 'business';
  name: string;
  /** USD per user per month, billed yearly. */
  price: number;
  /** Most users; null = unlimited. */
  maxUsers: number | null;
  /** Custom fields per project; null = unlimited. */
  maxCustomFields: number | null;
  storageGb: number;
  highlights: string[];
}

export const PRICING = {
  currency: 'USD',
  /** Paid plans are free until billing ships (Week 8). */
  billingLive: false,
  maxFileMb: 25,
  plans: [
    { id: 'free', name: 'Free', price: 0, maxUsers: 10, maxCustomFields: 3, storageGb: 2, highlights: ['Up to 10 users', 'Boards, sprints, QA, Drive', '3 custom fields per project', '2 GB storage'] },
    { id: 'pro', name: 'Pro', price: 7, maxUsers: null, maxCustomFields: null, storageGb: 50, highlights: ['Unlimited users', 'Unlimited custom fields', '50 GB storage', 'Everything in Free'] },
    // Business 200 GB is proposed (week 8), owner to confirm; keep equal to Plans.StorageQuotaBytes.
    { id: 'business', name: 'Business', price: 13, maxUsers: null, maxCustomFields: null, storageGb: 200, highlights: ['Everything in Pro', '200 GB storage', 'More admin features as they ship'] },
  ] as PlanInfo[],
} as const;
