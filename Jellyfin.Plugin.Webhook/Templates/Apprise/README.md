# Apprise Templates

[Apprise API](https://github.com/caronc/apprise-api) passes your notifications on to [over 100 services](https://appriseit.com/services/) such as Discord, Telegram, ntfy, Signal, email and more.

## Usage

1. Click on the Webhook plugin
2. Click on ``Add Apprise Destination``
3. Enter a name
4. Enter your Apprise API server:
   - **Apprise Server URL**: for example ``http://apprise:8000`` or ``https://example.com/apprise``
   - **Username** and **Password**: only if your Apprise API server asks for a login. The username can be left empty.
   - **Config ID**: the ID of a configuration saved on your Apprise API server. It can only contain letters (a-z), numbers, ``-`` and ``_``. If this and the Apprise URLs are both empty, the server's default URLs (``APPRISE_STATELESS_URLS``) are notified.
5. Check your desired notification types
6. Paste the desired template (for example [Item Added](./ItemAdded.handlebars)) and enter a Title Template (for example ``{{{Name}}} added``)
7. Choose where the notification goes:
   - **Tags**: only notify the services in the saved configuration (set by **Config ID**) with these tags. Use a comma for "or" (``tv, movies``) and a space for "and" (``tv admin``). Use ``all`` to notify every service.
   - **Apprise URLs**: notify these Apprise URLs directly (for example ``discord://webhook_id/webhook_token``). Click ``Add Apprise URL`` for each one. The [Apprise URL Builder](https://appriseit.com/url-builder/) can help you make one.
8. Click ``Save``

Where a notification goes:

- **Apprise URLs only**: just those URLs. The saved configuration is not notified.
- **Tags only**: the services in the saved configuration with those tags.
- **Apprise URLs and Tags**: those URLs, and the services in the saved configuration with those tags.
- **Neither**: the services in the saved configuration that have no tags, or the server's default URLs if there is no **Config ID**.

A failed login, plugin install or subtitle download, or a locked out user, is sent as an Apprise ``failure`` notification. A pending restart or a cancelled plugin install is sent as a ``warning``. Everything else is sent as ``info``.
