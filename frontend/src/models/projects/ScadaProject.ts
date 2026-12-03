import type { UserRole } from "../../types/UserRole";

export interface ScadaProject {
  id: string;
  name: string;
  description: string;   // optional
  role: UserRole;       // role of the logged-in user in this project
  instances: number;        
  screens: number;      // optional
  alarms: number;       // optional
  ownerId: string;
  configVersion: string;
  createdAt: string;
  updatedAt: string;
}