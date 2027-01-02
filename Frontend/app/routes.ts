import {
  index,
  layout,
  type RouteConfig,
  route,
} from "@react-router/dev/routes";

export default [
  layout("layout/auth-service.tsx", [
    layout("layout/authenticated.tsx", [
      layout("layout/navbar.tsx", [
        layout("layout/paywall.tsx", [
          index("routes/home/home.tsx"),
          route("sign_in", "routes/home/home.tsx", { id: "sign-in" }),
          route("announcements", "routes/announcements/announcements.tsx"),
          route("activities", "routes/activities/activities.tsx"),
          route("activities/create", "routes/edit-activity/edit-activity.tsx", {
            id: "create-activity",
          }),
          route(
            "activities/edit/:id",
            "routes/edit-activity/edit-activity.tsx",
            {
              id: "edit-activity",
            },
          ),
          route("activities/:id", "routes/activity/activity.tsx", {
            id: "activity-details",
          }),
          route("account", "routes/account/account.tsx"),
          route("external-links", "routes/external-links.tsx"),
          route(
            "announcements/create",
            "routes/edit-announcement/edit-announcement.tsx",
            { id: "create-announcement" },
          ),
          route(
            "announcements/edit/:id",
            "routes/edit-announcement/edit-announcement.tsx",
            { id: "edit-announcement" },
          ),

          layout("layout/admin.tsx", [
            route("admin/finances", "routes/admin/finances/finances.tsx"),
            route("admin/activities", "routes/admin/activities/activities.tsx"),
            route("admin/activities/:id", "routes/activity/activity.tsx", {
              id: "activity-details-admin",
            }),
            route(
              "admin/activities/create",
              "routes/edit-activity/edit-activity.tsx",
              { id: "create-activity-admin" },
            ),
            route(
              "admin/activities/edit/:id",
              "routes/edit-activity/edit-activity.tsx",
              { id: "edit-activity-admin" },
            ),
            route("admin/members", "routes/admin/members.tsx"),
            route(
              "admin/members/create-member",
              "routes/admin/create-member/create-member.tsx",
            ),
            route(
              "admin/members/:id",
              "routes/admin/edit-member/edit-member.tsx",
            ),
            route("admin/groups", "routes/admin/groups.tsx"),
            route("admin/groups/:id", "routes/admin/edit-group/edit-group.tsx"),
            route("admin/connectors", "routes/admin/connectors/connectors.tsx"),
            route("admin/statistics", "routes/admin/statistics/statistics.tsx"),
            route("admin/settings", "routes/admin/settings/settings.tsx"),
          ]),
        ]),
        route("update-account-status", "routes/update-account-status.tsx"),
        route("403", "routes/forbidden.tsx"),
        route("*", "routes/not-found.tsx"),
      ]),
    ]),

    route("confirm-mail", "routes/confirm-mail.tsx"),

    route("login", "routes/auth/login.tsx"),
    route("logout", "routes/auth/logout.tsx"),
  ]),
  route("register", "routes/register.tsx"),
  route("app", "routes/install-app.tsx"),

  route("favicon.svg", "routes/app-assets/favicon.ts"),
  route("app-icon.svg", "routes/app-assets/app-icon.ts", { id: "app-icon" }),
  route("app-icon-maskable.svg", "routes/app-assets/app-icon.ts", {
    id: "app-icon-maskable",
  }),
  route("manifest.webmanifest", "routes/app-assets/manifest.ts"),
  ...[
    "apple-touch-icon.png",
    "app-icon-192.png",
    "app-icon-512.png",
    "app-icon-maskable-512.png",
  ].map((path) =>
    route(path, "routes/app-assets/app-icon-png.ts", { id: path }),
  ),
] satisfies RouteConfig;
