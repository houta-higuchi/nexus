const lists = {
  Users: 'User.List',
  Roles: 'Role.List',
  Applications: 'Application.List',
  Clients: 'Client.List',
  Sessions: 'Session.List',
  Audit: 'Audit.List',
};

export function canOperate(permissions: string[], operation: string) {
  const profiles = ['User.List', 'User.Update', 'User.Get'].includes(operation);
  const marker = profiles ? 'IAM.Profiles.Active' : 'IAM.Management.Active';
  return !permissions.includes(marker) || permissions.includes(`IAM.${operation}`);
}

// Retain original grants for separate IAM pages (machines, manifests and organizations).
export function menuPermissions(permissions: string[]) {
  const menus = new Set(permissions);
  for (const [group, list] of Object.entries(lists)) {
    if (permissions.includes(`IAM.${group}`) && canOperate(permissions, list)) {
      menus.add(`IAM.${list}`);
    }
  }
  return [...menus];
}
