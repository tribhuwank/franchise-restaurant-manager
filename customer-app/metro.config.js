const path = require('path');
const { getDefaultConfig } = require('expo/metro-config');

const config = getDefaultConfig(__dirname);
// The app shares the customer website's Nepali and Hindi texts, so a wording is only translated once.
config.watchFolders = [...config.watchFolders, path.resolve(__dirname, '../web/apps/shop/src/lib')];
module.exports = config;
