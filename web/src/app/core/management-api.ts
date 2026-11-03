import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom, map } from 'rxjs';
import { API_ROOT } from './api';
import {
  managementAccess,
  ManagementAccess$Params,
} from '../generated/fn/management/management-access';
import {
  managementUsers,
  ManagementUsers$Params,
} from '../generated/fn/management/management-users';
import {
  changePermission,
  ChangePermission$Params,
} from '../generated/fn/management/change-permission';
import {
  managementAudit,
  ManagementAudit$Params,
} from '../generated/fn/management/management-audit';
import { listVenues, ListVenues$Params } from '../generated/fn/management/list-venues';
import { createVenue, CreateVenue$Params } from '../generated/fn/management/create-venue';
import { updateVenue, UpdateVenue$Params } from '../generated/fn/management/update-venue';
import { venueMembers, VenueMembers$Params } from '../generated/fn/management/venue-members';
import {
  assignVenueMember,
  AssignVenueMember$Params,
} from '../generated/fn/management/assign-venue-member';
import {
  removeVenueMember,
  RemoveVenueMember$Params,
} from '../generated/fn/management/remove-venue-member';
import { listHalls, ListHalls$Params } from '../generated/fn/management/list-halls';
import { createHall, CreateHall$Params } from '../generated/fn/management/create-hall';
import { updateHall, UpdateHall$Params } from '../generated/fn/management/update-hall';
import {
  createManagedEvent,
  CreateManagedEvent$Params,
} from '../generated/fn/management/create-managed-event';
@Injectable({ providedIn: 'root' })
export class ManagementApi {
  private readonly http = inject(HttpClient);
  private readonly origin = inject(API_ROOT).replace(/\/api\/v1\/?$/, '');
  managementAccess(params: ManagementAccess$Params = {}) {
    return firstValueFrom(
      managementAccess(this.http, this.origin, params).pipe(map((r) => r.body)),
    );
  }
  managementUsers(params: ManagementUsers$Params = {}) {
    return firstValueFrom(managementUsers(this.http, this.origin, params).pipe(map((r) => r.body)));
  }
  changePermission(params: ChangePermission$Params) {
    return firstValueFrom(
      changePermission(this.http, this.origin, params).pipe(map((r) => r.body)),
    );
  }
  managementAudit(params: ManagementAudit$Params = {}) {
    return firstValueFrom(managementAudit(this.http, this.origin, params).pipe(map((r) => r.body)));
  }
  listVenues(params: ListVenues$Params = {}) {
    return firstValueFrom(listVenues(this.http, this.origin, params).pipe(map((r) => r.body)));
  }
  createVenue(params: CreateVenue$Params) {
    return firstValueFrom(createVenue(this.http, this.origin, params).pipe(map((r) => r.body)));
  }
  updateVenue(params: UpdateVenue$Params) {
    return firstValueFrom(updateVenue(this.http, this.origin, params).pipe(map((r) => r.body)));
  }
  venueMembers(params: VenueMembers$Params) {
    return firstValueFrom(venueMembers(this.http, this.origin, params).pipe(map((r) => r.body)));
  }
  assignVenueMember(params: AssignVenueMember$Params) {
    return firstValueFrom(
      assignVenueMember(this.http, this.origin, params).pipe(map((r) => r.body)),
    );
  }
  removeVenueMember(params: RemoveVenueMember$Params) {
    return firstValueFrom(
      removeVenueMember(this.http, this.origin, params).pipe(map((r) => r.body)),
    );
  }
  listHalls(params: ListHalls$Params) {
    return firstValueFrom(listHalls(this.http, this.origin, params).pipe(map((r) => r.body)));
  }
  createHall(params: CreateHall$Params) {
    return firstValueFrom(createHall(this.http, this.origin, params).pipe(map((r) => r.body)));
  }
  updateHall(params: UpdateHall$Params) {
    return firstValueFrom(updateHall(this.http, this.origin, params).pipe(map((r) => r.body)));
  }
  createManagedEvent(params: CreateManagedEvent$Params) {
    return firstValueFrom(
      createManagedEvent(this.http, this.origin, params).pipe(map((r) => r.body)),
    );
  }
}
