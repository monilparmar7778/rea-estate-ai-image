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
