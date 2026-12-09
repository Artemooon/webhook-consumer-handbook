const { timingSafeEqual } = require('node:crypto');

function basicAuth(username, password) {
  if (!username || username.includes(':') || !password) {
    throw new Error('Configure a webhook username and password');
  }

  const expected = Buffer.from(Buffer.from(`${username}:${password}`).toString('base64'));
  return (req, res, next) => {
    const match = /^Basic ([A-Za-z0-9+/]+=*)$/i.exec(req.get('Authorization') || '');
    const token = Buffer.from(match?.[1] || '');
    if (token.length !== expected.length || !timingSafeEqual(token, expected)) {
      return res.set('WWW-Authenticate', 'Basic realm="webhooks"').sendStatus(401);
    }
    next();
  };
}

module.exports = { basicAuth };
