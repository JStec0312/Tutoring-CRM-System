const { getDefaultConfig } = require('expo/metro-config');

const config = getDefaultConfig(__dirname);

config.resolver.resolveRequest = (context, moduleName, platform) => {
  if (
    platform === 'web' &&
    moduleName === '@excalidraw/excalidraw/index.css'
  ) {
    let condition = 'production';

    if (context.dev) {
      condition = 'development';
    }

    return context.resolveRequest(
      {
        ...context,
        unstable_conditionNames: [
          ...context.unstable_conditionNames,
          condition,
        ],
      },
      moduleName,
      platform,
    );
  }

  return context.resolveRequest(context, moduleName, platform);
};

module.exports = config;