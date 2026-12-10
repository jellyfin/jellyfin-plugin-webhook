# Apprise Templates

[Apprise API](https://github.com/caronc/apprise-api) passes your notifications on to [over 100 services](https://appriseit.com/services/) such as Discord, Telegram, ntfy, Signal, email and more.

## Usage

1. Click on the Webhook plugin
2. Click on ``Add Apprise Destination``
3. Enter a name
4. Enter your Apprise API server:
   - **Apprise Server URL**: for example ``http://apprise:8000`` or ``https://example.com/apprise``
   - **Username** and **Password**: only if your Apprise API server asks for a login. The username can be left empty.
   - **Config ID**: the ID of a configuration saved on your Apprise API server. It can only contain letters, numbers, ``-`` and ``_``. If this is empty, the server's default URLs (``APPRISE_STATELESS_URLS``) are notified.
   - **Tags**: only notify the services in the saved configuration with these tags. Use a comma for "or" (``tv, movies``) and a space for "and" (``tv admin``). Use ``all`` to notify every service. Leave it empty to notify the services that have no tags. Tags need a **Config ID**.
5. Check your desired notification types
6. Paste the desired template (for example [Item Added](./ItemAdded.handlebars)) and enter a Title Template (for example ``{{{Name}}} added``)
7. Set **Template Format** to the format your template is written in: ``Text``, ``Markdown`` or ``HTML``. Apprise converts it to what each service supports, so a Markdown template still reads well in an email or a text message.
8. Click ``Save``

A failed login, plugin install or subtitle download, or a locked out user, is sent as an Apprise ``failure`` notification. A pending restart or a cancelled plugin install is sent as a ``warning``. Everything else is sent as ``info``.
