// Optional refresh of the offline Data Dragon catalog. Run with node scripts/assets.js 16.24.1
const { promisify } = require('node:util')
const execFile = promisify(require('node:child_process').execFile)
const fs = require('node:fs/promises')
const version = process.argv[2]
if (!/^\d+\.\d+\.\d+$/.test(version)) throw Error('Expected a Data Dragon patch number')
async function download(path) {
  const {stdout} = await execFile('curl.exe', ['-fsSL','--max-time','20','--retry','2',
    'https://ddragon.leagueoflegends.com/cdn/' + version + '/' + path], {encoding:'buffer', windowsHide:true})
  return stdout
}
async function main() {
  const champions = Object.values(JSON.parse(await download('data/zh_CN/champion.json')).data)
  await fs.mkdir('ui/icons', {recursive:true})
  const names = {}
  for (const {key,name,title} of champions) names[key] = {name:title, title:name}
  const pending = [...champions]
  await Promise.all(Array.from({length:6}, async () => {
    while (pending.length) {
      const {id,key} = pending.pop()
      if (!/^\w+$/.test(id) || !/^\d+$/.test(key)) throw Error('Invalid champion')
      const icon = await download('img/champion/' + id + '.png')
      if (icon.readUInt32BE() !== 0x89504e47) throw Error('Invalid icon')
      await fs.writeFile('ui/icons/' + key + '.png', icon)
    }
  }))
  await fs.writeFile('champions.json', JSON.stringify({version,names}, null, 2) + '\n')
  console.log(champions.length, 'champions')
}
main().catch(e => { console.error(e.message); process.exitCode=1 })
