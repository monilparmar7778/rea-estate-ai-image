export interface OrganizationMembership {
  organizationId: string;
  organizationName: string;
  role: 'Admin' | 'Agent' | 'AgencyOwner';
}

export interface CurrentUser {
  id: string;
  email: string;
  firstName: string;
  lastName: string;
  phone?: string;
  organizations: OrganizationMembership[];
  /** Phase 20 - shows/hides the admin dashboard link and guards its route. The real authorization boundary is server-side (the JWT's own claim/policy), this only controls what the UI offers. */
  isPlatformAdmin?: boolean;
}

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
  accessTokenExpiresAt: string;
  user: CurrentUser;
}

export interface RegisterRequest {
  email: string;
  password: string;
  firstName: string;
  lastName: string;
  phone?: string;
  organizationName: string;
}

export interface LoginRequest {
  email: string;
  password: string;
}
