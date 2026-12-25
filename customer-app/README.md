# Nepali Grains customer app

The phone app customers order from: menu, basket, delivery or pickup, payment, live tracking, past orders, saved addresses and alerts. It uses the same `/api/shop` endpoints as the ordering website (`web/apps/shop`), so both show the same menu, prices and orders. Staff and riders use the separate app in `mobile/`.

React Native with Expo (Expo Router) and TypeScript. Android package `com.nepaligrains.customer`. iPhone hasn't been built or tried.

## Run it

```bash
npm install
EXPO_PUBLIC_API_URL=http://localhost:5080 EXPO_PUBLIC_SHOP_URL=http://localhost:3000 npx expo start   # press w for the browser
npx tsc --noEmit && npm test
```

## Make an Android file

`scripts/build-apk.sh` makes an installable file with Docker and Node only, no Expo account:

```bash
KEYSTORE=/path/customer-app.jks KEYSTORE_PASSWORD=... ./scripts/build-apk.sh nepali-grains.apk
```

- Always use the same signing key, or phones refuse the update. It is not the staff app's key. Never commit it.
- Raise `android.versionCode` in `app.json` for each new file.
- The server addresses are in the `preview` profile in `eas.json`.

## How it behaves

- **Signing in is optional.** A guest's orders are remembered on the phone. When they sign in, those orders join the account if they carry the same number. Signing out clears the person's details from the phone.
- **Signing up** takes a code texted to the number. When the server can't send texts, the account is made without one and its wallet stays closed until the number is confirmed on the Account tab.
- **An order is placed once.** Pressing the button again after the connection drops sends the same order id (`lib/checkout.ts`).
- **Paying by wallet** opens the provider's page over the app. The order screen keeps asking the server until the payment is confirmed.
- **Photos.** A dish shows the restaurant's own photo, or a stock photo with a line saying it is for illustration (`docs/DISH-PHOTOS.md`).
- **Cartoons on the order screen** show the step the order is at. They are drawn once in the website's `web/apps/shop/src/lib/cook-scenes.ts` and stand still when the phone has motion turned off.
- **Location** is read only when the customer taps to share it.
- **Deleting the account** is on the Account tab, and on the website at `/account#delete`. Google Play requires both.
- **Texts** come from the website's `shop-strings.ts`, with the app's own in `lib/strings.ts`. The Nepali and Hindi still need a native speaker's check.
- The 3D dish view, table bookings, gift cards, catering and help stay on the website. The app opens the last four there.

## Alerts

The first order asks for permission; allowing it is the only switch. After a no, the Account tab can turn alerts on. This permission is only for the customer's own orders: offers would need a separate yes and their own channel.

The phone asks the server for news itself and shows the alert, so no push account is needed (`lib/alerts.ts`):

- App open: every 20 seconds.
- App closed: Android wakes it about every 15 minutes, and less often on low battery, so an alert can come late. A phone that restricts background apps may skip them.

Instant alerts to a closed app need Google's free Firebase service (Android delivers all push through it), its `google-services.json` in this folder, and a server endpoint that stores each phone's push token.
