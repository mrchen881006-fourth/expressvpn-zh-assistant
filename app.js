(() => {
  const toggle = document.querySelector('.nav-toggle')
  const nav = document.querySelector('.nav')
  if (toggle && nav) {
    toggle.addEventListener('click', () => {
      const open = !nav.classList.contains('open')
      nav.classList.toggle('open', open)
      toggle.setAttribute('aria-expanded', String(open))
    })
    nav.querySelectorAll('a').forEach((link) => {
      link.addEventListener('click', () => {
        nav.classList.remove('open')
        toggle.setAttribute('aria-expanded', 'false')
      })
    })
  }

  const copyButton = document.getElementById('copy-address')
  const toast = document.getElementById('toast')
  let toastTimer
  function showToast(text) {
    if (!toast) return
    toast.textContent = text
    toast.classList.add('show')
    clearTimeout(toastTimer)
    toastTimer = setTimeout(() => toast.classList.remove('show'), 2400)
  }

  async function copyText(text) {
    if (navigator.clipboard && window.isSecureContext) {
      await navigator.clipboard.writeText(text)
      return
    }
    const area = document.createElement('textarea')
    area.value = text
    area.setAttribute('readonly', '')
    area.style.position = 'fixed'
    area.style.opacity = '0'
    document.body.appendChild(area)
    area.select()
    const ok = document.execCommand('copy')
    area.remove()
    if (!ok) throw new Error('copy failed')
  }

  if (copyButton) {
    copyButton.addEventListener('click', async () => {
      const address = copyButton.dataset.address || ''
      try {
        await copyText(address)
        copyButton.textContent = '已复制 ✓'
        showToast('已复制 TRON 地址：' + address)
        setTimeout(() => { copyButton.textContent = '复制地址' }, 2200)
      } catch {
        showToast('复制失败，请手动选择地址复制')
      }
    })
  }

  const reveals = document.querySelectorAll('.reveal')
  if ('IntersectionObserver' in window && !window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
    const observer = new IntersectionObserver((entries) => {
      entries.forEach((entry) => {
        if (entry.isIntersecting) {
          entry.target.classList.add('visible')
          observer.unobserve(entry.target)
        }
      })
    }, { threshold: 0.08, rootMargin: '0px 0px -40px 0px' })
    reveals.forEach((el) => observer.observe(el))
  } else {
    reveals.forEach((el) => el.classList.add('visible'))
  }
})()
