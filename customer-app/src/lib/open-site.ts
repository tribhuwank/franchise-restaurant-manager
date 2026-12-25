import * as WebBrowser from 'expo-web-browser';
import { SHOP_URL } from './api';

/** Opens a page of the website over the app. Close it and the app is where it was. */
export const openSite = (path: string) => { WebBrowser.openBrowserAsync(`${SHOP_URL}${path}`).catch(() => {}); };
export const openPayment = (url: string) => WebBrowser.openBrowserAsync(url).catch(() => {});
